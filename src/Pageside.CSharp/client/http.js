// Talks to servers: with the classes marked [Server], and with HttpClient. What depends on a type comes from
// Pageside.CSharp.Generator, see WebJson.cs.

/** Sends a request, and waits for all of the answer. */
export async function send(method, url, body, signal, options) {
  try {
    const response = await fetch(url, {
      method,
      signal,
      body,
      headers: body === undefined ? {} : { 'Content-Type': 'application/json; charset=utf-8' },
      ...options,
    })
    return { status: response.status, reason: response.statusText, ok: response.ok, text: await response.text() }
  } catch (error) {
    if (signal?.aborted) net.cancel()
    net.fail('HttpRequestException', error.message)
  }
}

/** The same as EnsureSuccessStatusCode. */
export function ensure(response) {
  if (response.ok) return response
  const { status, reason, isCall } = response
  const errors = errorsOf(response)
  // What is wrong with the arguments of a call is meant for the user.
  throw Object.assign(net.error('HttpRequestException', isCall && errors ? Object.values(errors).flat().join(' ')
    : `Response status code does not indicate success: ${status}${reason && ` (${reason})`}.`), { status, errors })
}

export const getText = async (url, signal) => ensure(await send('GET', url, undefined, signal)).text
export const getJson = async (method, url, read, signal) => fromJson(ensure(await send(method, url, undefined, signal)), read)

/** Calls a method on the server. What it returns is written by the page, and not as ordinary JSON. */
export async function call(name, body, signal, read) {
  const response = await send('POST', import.meta.url.replace(/[^/]*$/, name), body, signal, {
    // The last header makes the server say that the user has to log in, instead of sending them to a page where they can. It also tells
    // that files don't come from a form on another site. The browser writes the type of a form itself.
    headers: { ...typeof body === 'string' && { 'Content-Type': 'application/json; charset=utf-8' }, 'X-Requested-With': 'XMLHttpRequest' },
    redirect: 'error',
  })
  response.isCall = true
  const { text } = ensure(response)
  const value = text === '' ? null : JSON.parse(text)
  return read ? read(value) : value
}

/** The files in the JSON that is written now. */
let files = []

/** What a method that takes files is sent: a form with the arguments as JSON, and the files. In the JSON, a file is its number. */
export function withFiles(write) {
  files = []
  const form = new FormData()
  form.append('arguments', write())
  files.forEach((file, i) => form.append(i, file))
  return form
}

export const writeFile = x => x == null ? 'null' : String(files.push(x) - 1)

/** What isn't valid, as ASP.NET tells it: lists of messages, by what they are about. client/form.js shows them at the fields. */
function errorsOf({ status, text }) {
  if (status !== 400) return
  try {
    const { errors } = JSON.parse(text)
    return isObject(errors) && Object.values(errors).every(Array.isArray) ? errors : undefined
  } catch {
    // Then it is some other answer.
  }
}

// ---- Reading JSON

const bad = () => net.fail('JsonException', 'The JSON value could not be converted.')
const matched = (x, pattern) => (typeof x === 'string' && pattern.exec(x)) || bad()

/** @param read Makes a value of what is in the JSON. */
export async function fromJson({ text }, read) {
  let value
  try {
    // The numbers are kept as text, since JavaScript would forget the decimals of 12.50 and the end of a long.
    value = JSON.parse(text.replace(/"[^"\\]*(?:\\.[^"\\]*)*"|-?\d[\d.eE+-]*/g, x => x[0] === '"' ? x : `"${x}"`))
  } catch {
    net.fail('JsonException', 'The input is not valid JSON.')
  }
  return read(value)
}

export const isObject = x => x != null && (typeof x === 'object' && !Array.isArray(x) || bad())

/** What a property has in the JSON, whatever the case of its name is. */
export function member(x, name, read, otherwise) {
  const key = Object.hasOwn(x, name) ? name : Object.keys(x).find(k => k.toLowerCase() === name.toLowerCase())
  return key === undefined ? otherwise : read(x[key])
}

const number = x => matched(x, /^-?\d+(\.\d+)?(e[+-]?\d+)?$/i)[0]
export const integer = (low, high) => x => net.parseInteger(number(x), low, high, net.invariant) ?? bad()
export const readDouble = x => Number(number(x))
/** One with a larger exponent than this is far from what a decimal can be. */
export const readDecimal = x => /e[+-]?\d{3}/i.test(x) ? bad() : net.decimal(number(x))
export const readBool = x => typeof x === 'boolean' ? x : bad()
export const readString = x => x == null ? null : typeof x === 'string' ? x : bad()
export const readChar = x => matched(x, /^[^]$/)[0]
export const readGuid = x => matched(x, /^[\da-f]{8}(-[\da-f]{4}){3}-[\da-f]{12}$/i)[0].toLowerCase()

/** An enum is its number or its name, since servers differ. */
export const enumeration = names => x => /^-?\d+$/.test(x) ? Number(x) : member(names, String(x), v => v) ?? bad()

export const list = read => x => x == null ? null : Array.isArray(x) ? x.map(i => read(i)) : bad()
export const set = read => x => net.maybe(list(read)(x), items => new Set(items))
export const map = (readKey, read) => x => isObject(x) ? new Map(Object.entries(x).map(([k, v]) => [readKey(k), read(v)])) : null

const day = '(\\d{4})-(\\d\\d)-(\\d\\d)'
const clock = '(\\d\\d):(\\d\\d)(?::(\\d\\d)(?:\\.(\\d{1,16}))?)?'
const patterns = {
  date: new RegExp(`^${day}$`),
  time: new RegExp(`^${clock}$`),
  span: new RegExp(`^(-)?(?:(\\d+)\\.)?${clock}$`),
  both: new RegExp(`^${day}(?:T${clock}(?:(Z)|([+-])(\\d\\d):(\\d\\d))?)?$`),
}

const fraction = (digits = '') => BigInt(digits.slice(0, 7).padEnd(7, '0'))
const ticks = (h = 0, m = 0, s = 0, f) => h < 24 && m < 60 && s < 60 ? net.time(h, m, s) + fraction(f) : bad()

function dayNumber(y, m, d) {
  try {
    return net.date(Number(y), Number(m), Number(d))
  } catch {
    bad()
  }
}

export const readDate = x => dayNumber(...matched(x, patterns.date).slice(1))
export const readTime = x => ticks(...matched(x, patterns.time).slice(1))

export function readSpan(x) {
  const [, minus, days = 0, ...rest] = matched(x, patterns.span)
  const size = BigInt(days) * net.day + ticks(...rest)
  return minus ? -size : size
}

/** The ticks as they are written, and the offset in minutes if there is one. */
function dateAndTime(x) {
  const [, y, m, d, h, min, s, f, utc, sign, oh, om] = matched(x, patterns.both)
  const offset = utc ? 0 : sign && (sign === '-' ? -1 : 1) * (oh * 60 + Number(om))
  return [net.midnight(dayNumber(y, m, d)) + ticks(h, min, s, f), offset]
}

const epoch = net.midnight(net.date(1970, 1, 1))
/** How far from UTC the browser is, in minutes. */
const localOffset = utcTicks => -new Date(Number((utcTicks - epoch) / 10000n)).getTimezoneOffset()

export function readDateTime(x) {
  const [written, offset] = dateAndTime(x)
  if (!offset && !/[+-]00:00$/.test(x)) return written
  const utc = written - net.time(0, offset)
  return utc + net.time(0, localOffset(utc))
}

export function readDateTimeOffset(x) {
  const [written, offset] = dateAndTime(x)
  return [written, offset ?? localOffset(written - net.time(0, localOffset(written)))]
}

// ---- Writing JSON

export const writeString = x => x == null ? 'null' : JSON.stringify(x)
const finite = x => Number.isFinite(x) ? x : net.fail('ArgumentException', 'Infinity and NaN can\'t be written as JSON.')
export const writeDouble = x => net.doubleText(finite(x), net.invariant)
export const writeFloat = x => net.floatText(finite(x), net.invariant)
export const writeDecimal = x => net.decimalText(x, net.invariant)
export const writeDate = x => `"${net.dateText(net.midnight(x), 'yyyy-MM-dd', net.invariant)}"`
export const writeSpan = x => `"${net.spanText(x)}"`
const timestamp = x => net.dateText(x, 's', net.invariant)
  + (x % 10_000_000n ? `.${String(x % 10_000_000n).padStart(7, '0').replace(/0+$/, '')}` : '')
export const writeDateTime = x => `"${timestamp(x)}"`
export const writeDateTimeOffset = ([x, offset]) => `"${timestamp(x)}${net.dateText(x, 'zzz', net.invariant, offset)}"`
export const writeList = (x, write) => x == null ? 'null' : `[${[...x].map(i => write(i)).join()}]`
export const writeMap = (x, write) => x == null ? 'null' : `{${[...x].map(([k, v]) => `${JSON.stringify(String(k))}:${write(v)}`).join()}}`
