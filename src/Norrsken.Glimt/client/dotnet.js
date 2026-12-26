// The parts of .NET that pages use, for the code that Norrsken.Glimt.Generator writes.
//
// An int, a double, an enum and a DateOnly (its day number) are numbers. A long, a DateTime, a TimeOnly and a TimeSpan
// (their ticks) are BigInt. A char and a Guid are strings. A list is an array, a Dictionary is a Map and a HashSet is a
// Set. A decimal is a Decimal, and a DateTimeOffset is its ticks and its offset in minutes.

const fail = (type, message) => { throw Object.assign(new Error(message), { name: type }) }

// ---- Decimals

const largest = 2n ** 96n - 1n
const powers = Array.from({ length: 60 }, (_, i) => 10n ** BigInt(i))
const power = n => powers[n] ?? 10n ** BigInt(n)
const abs = x => (x < 0n ? -x : x)

class Decimal {
  /** The value is digits / 10^scale. */
  constructor(digits, scale) {
    this.digits = digits
    this.scale = scale
  }
}

/** Divides, and rounds to the nearest. */
function divideRound(a, b, awayFromZero) {
  const quotient = a / b
  const twice = abs(a % b) * 2n
  const up = twice > abs(b) || (twice === abs(b) && (awayFromZero || quotient % 2n !== 0n))
  return up ? quotient + (a < 0n !== b < 0n ? -1n : 1n) : quotient
}

/** A decimal has 28 or 29 digits. */
function fit(digits, scale) {
  let drop = Math.max(0, scale - 28)
  while (abs(digits) / power(drop) > largest) drop++
  if (drop > 0) {
    let rounded = divideRound(digits, power(drop), false)
    if (abs(rounded) > largest) rounded = divideRound(digits, power(++drop), false)
    digits = rounded
  }
  if (scale < drop) fail('OverflowException', 'Value was either too large or too small for a Decimal.')
  return new Decimal(digits, scale - drop)
}

/** Reads a number as it is written in code and in JSON. */
export function decimal(text) {
  const [, sign, whole, fraction = '', exponent = '0'] = /^(-?)(\d*)\.?(\d*)(?:e([+-]\d+))?$/i.exec(text)
  const scale = fraction.length - Number(exponent)
  const digits = BigInt(sign + whole + fraction)
  return scale < 0 ? fit(digits * power(-scale), 0) : fit(digits, scale)
}

export function decimalFromDouble(x) {
  if (!(Math.abs(x) < 7.9228162514264338e28)) fail('OverflowException', 'Value was either too large or too small for a Decimal.')
  const { digits, scale } = decimal(significant(x))
  return trim(digits, scale, 0)
}

/** Writes a number with 15 digits. What is exactly halfway goes to the even digit. */
function significant(x) {
  const [digits, exponent] = Math.abs(x).toExponential(80).replace('.', '').split('e')
  const isHalf = /^50*$/.test(digits.slice(15)) && /[02468]/.test(digits[14])
  return isHalf ? `${x < 0 ? '-' : ''}${digits.slice(0, 15)}e${signed(exponent - 14)}` : x.toPrecision(15)
}

const signed = x => (x < 0 ? '' : '+') + x

function trim(digits, scale, least) {
  while (scale > least && digits % 10n === 0n) {
    digits /= 10n
    scale--
  }
  return new Decimal(digits, scale)
}

const align = (a, b) => a.scale >= b.scale
  ? [a.digits, b.digits * power(a.scale - b.scale), a.scale]
  : [a.digits * power(b.scale - a.scale), b.digits, b.scale]

export function decimalAdd(a, b) {
  const [x, y, scale] = align(a, b)
  return fit(x + y, scale)
}

export const decimalNegate = a => new Decimal(-a.digits, a.scale)
export const decimalSubtract = (a, b) => decimalAdd(a, decimalNegate(b))

export function decimalMultiply(a, b) {
  const scale = a.scale + b.scale
  // .NET forgets the decimals of a product that is this close to zero.
  return scale > 47 && abs(a.digits) < 2n ** 32n && abs(b.digits) < 2n ** 32n ? new Decimal(0n, 0) : fit(a.digits * b.digits, scale)
}

export function decimalDivide(a, b) {
  if (b.digits === 0n) fail('DivideByZeroException', 'Attempted to divide by zero.')
  const scale = a.scale - b.scale
  if (scale >= 0 && a.digits % b.digits === 0n) return new Decimal(a.digits / b.digits, scale)
  const more = 60
  const { digits, scale: fitted } = fit(divideRound(a.digits * power(more), b.digits, false), scale + more)
  return trim(digits, fitted, 0)
}

export function decimalRemainder(a, b) {
  if (b.digits === 0n) fail('DivideByZeroException', 'Attempted to divide by zero.')
  const [x, y, scale] = align(a, b)
  return abs(x) < abs(y) ? a : new Decimal(x % y, scale)
}

export function decimalCompare(a, b) {
  if (a == null || b == null) return compare(a == null ? null : 1, b == null ? null : 1)
  const [x, y] = align(a, b)
  return compare(x, y)
}

export const decimalEquals = (a, b) => decimalCompare(a, b) === 0
export const decimalKey = a => { const { digits, scale } = trim(a.digits, a.scale, 0); return `${digits}e${scale}` }
export const decimalToNumber = a => Number(`${a.digits}e${-a.scale}`)
export const decimalToInteger = a => a.digits / power(a.scale)
export const decimalAbs = a => new Decimal(abs(a.digits), a.scale)

export function decimalRound(a, decimals = 0, mode = 0) {
  if (a.scale <= decimals) return a
  const unit = power(a.scale - decimals)
  const rounded = mode === 2 ? a.digits / unit : divideRound(a.digits, unit, mode === 1)
  const floor = a.digits / unit - (a.digits < 0n && a.digits % unit !== 0n ? 1n : 0n)
  return new Decimal(mode === 3 ? floor : mode === 4 ? floor + (a.digits % unit !== 0n ? 1n : 0n) : rounded, decimals)
}

function decimalDigits({ digits, scale }) {
  const text = abs(digits).toString().padStart(scale + 1, '0')
  return [text.slice(0, text.length - scale), text.slice(text.length - scale)]
}

// ---- Other numbers

const overflow = () => fail('OverflowException', 'Arithmetic operation resulted in an overflow.')

export function divide(a, b) {
  if (b == 0) fail('DivideByZeroException', 'Attempted to divide by zero.')
  if (a === -2147483648 && b === -1) overflow()
  return typeof a === 'bigint' ? a / b : Math.trunc(a / b) + 0
}

export function remainder(a, b) {
  if (b == 0) fail('DivideByZeroException', 'Attempted to divide by zero.')
  return typeof a === 'bigint' ? a % b : a % b + 0
}

/** Converts to a whole number between two limits. */
export const toInteger = (x, low, high) => Number.isNaN(x) ? 0 : Math.trunc(Math.min(Math.max(x, low), high)) + 0
export const toLong = (x, low, high) => Number.isNaN(x) ? 0n : x <= Number(low) ? low : x >= Number(high) ? high : BigInt(Math.trunc(x))

export function limit(x, low, high) {
  if (x < low || x > high) overflow()
  return x
}

export function round(x, decimals = 0, mode = 0) {
  if (!Number.isFinite(x) || Math.abs(x) >= 1e16) return x
  const scale = 10 ** decimals
  const scaled = x * scale
  const whole = Math.trunc(scaled)
  const rest = Math.abs(scaled - whole)
  const away = mode === 0 ? rest > 0.5 || (rest === 0.5 && whole % 2 !== 0) : mode === 1 ? rest >= 0.5
    : mode === 3 ? scaled < whole : mode === 4 ? scaled > whole : false
  return (away ? whole + Math.sign(scaled) : whole) / scale
}

const spaces = /^[\t-\r ]+|[\t-\r ]+$/g

/** Reads a whole number that someone has written, or gives null. */
export function parseInteger(text, low, high, c = culture) {
  const number = text?.replace(spaces, '').replace(c.minus, '-')
  if (number == null || !/^[+-]?\d+$/.test(number)) return null
  const value = BigInt(number.replace('+', ''))
  return value < low || value > high ? null : typeof low === 'bigint' ? value : Number(value)
}

export function parseDecimal(text, c = culture) {
  const number = parseNumber(text, c)
  return number === null ? null : decimal(number)
}

export function parseDouble(text, c = culture) {
  const number = parseNumber(text, c, true)
  return number === null ? null : Number(number)
}

function parseNumber(text, c, exponent) {
  if (text == null) return null
  let number = text.replace(spaces, '')
  // A minus sign and a space can be written in more than one way.
  number = number.replace(c.minus, '-').replace('\u2212', '-').replaceAll(c.n.group, '')
  if (/\s/.test(c.n.group)) number = number.replaceAll(/[ \u00a0\u202f]/g, '')
  number = number.replace(c.point, '.')
  return (exponent ? /^[+-]?(\d+\.?\d*|\.\d+)(e[+-]?\d+)?$/i : /^[+-]?(\d+\.?\d*|\.\d+)$/).test(number) ? number.replace('+', '') : null
}

export const required = value => value ?? fail('FormatException', 'The input string was not in a correct format.')

// ---- Text of numbers

const numbers = { digits: 2, positive: 'n', negative: '-n', point: '.', group: ',', sizes: [3] }

export const invariant = {
  name: '', minus: '-', point: '.', infinity: 'Infinity', nan: 'NaN',
  n: numbers,
  p: { ...numbers, positive: 'n %', negative: '-n %' },
  c: { ...numbers, positive: '¤n', negative: '(¤n)' },
  dates: {
    months: ['January', 'February', 'March', 'April', 'May', 'June', 'July', 'August', 'September', 'October', 'November', 'December'],
    shortMonths: ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'],
    days: ['Sunday', 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday'],
    shortDays: ['Sun', 'Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat'],
    am: 'AM', pm: 'PM', date: '/', time: ':',
    d: 'MM/dd/yyyy', D: 'dddd, dd MMMM yyyy', t: 'HH:mm', T: 'HH:mm:ss', M: 'MMMM dd', Y: 'yyyy MMMM',
  },
}

let culture = invariant
let collator = new Intl.Collator('und')

/** Uses the culture that the server used. */
export function setCulture(value) {
  culture = value
  collator = new Intl.Collator(value.name || 'und')
}

/** The digits before and after the point, rounded to a number of decimals. */
function digitsOf(x, decimals) {
  if (x instanceof Decimal) {
    const rounded = decimalRound(x, decimals, 1)
    const [whole, fraction] = decimalDigits(rounded)
    return [rounded.digits < 0n, whole, fraction.padEnd(decimals, '0')]
  }
  if (typeof x === 'bigint') return [x < 0n, abs(x).toString(), '0'.repeat(decimals)]
  const size = Math.abs(x)
  const [whole, fraction = ''] = (size < 1e21 ? fixed(size, decimals) : BigInt(size).toString()).split('.')
  return [x < 0 || Object.is(x, -0), whole, fraction.padEnd(decimals, '0')]
}

/** The same as toFixed, except that what is exactly halfway goes to the even digit. */
function fixed(x, decimals) {
  const text = x.toFixed(decimals)
  const exact = x.toFixed(Math.min(100, decimals + 60))
  const cut = exact.indexOf('.') + 1 + decimals
  if (!/^50*$/.test(exact.slice(cut)) || !/[02468]\.?$/.test(exact.slice(0, cut))) return text
  return exact.slice(0, cut).replace(/\.$/, '')
}

function grouped(whole, sizes, separator) {
  const groups = []
  for (let i = 0; whole.length > 0; i++) {
    const size = sizes[Math.min(i, sizes.length - 1)] || whole.length
    groups.unshift(whole.slice(-size))
    whole = whole.slice(0, -size)
  }
  return groups.join(separator)
}

const special = (x, c) => Number.isNaN(x) ? c.nan : x === Infinity ? c.infinity : x === -Infinity ? c.minus + c.infinity : null

/** The same as ToString() for a whole number. */
export const integerText = (x, c = culture) => x < 0 ? c.minus + String(-x) : String(x)

export function decimalText(x, c = culture) {
  const [whole, fraction] = decimalDigits(x)
  return (x.digits < 0n ? c.minus : '') + whole + (fraction && c.point + fraction)
}

/** @param least The number of digits that is always written without an exponent. */
function shortText(x, c, least) {
  const other = special(x, c)
  if (other) return other
  const [, digit, more, exponent] = /^(\d)\.?(\d*)e(.+)$/.exec(Math.abs(x).toExponential())
  const digits = digit + more
  const whole = Number(exponent) + 1
  const text = whole > Math.max(least, digits.length) || whole < -3
    ? `${digit}${more && c.point + more}E${exponent < 0 ? c.minus : '+'}${pad(Math.abs(exponent))}`
    : whole <= 0 ? `0${c.point}${'0'.repeat(-whole)}${digits}`
    : digits.length > whole ? digits.slice(0, whole) + c.point + digits.slice(whole) : digits.padEnd(whole, '0')
  return (x < 0 || Object.is(x, -0) ? c.minus : '') + text
}

export const doubleText = (x, c = culture) => shortText(x, c, 17)

export function floatText(x, c = culture) {
  // The shortest number that becomes the same float.
  for (let digits = 1; digits < 9 && Number.isFinite(x); digits++) {
    const shortest = Number(x.toPrecision(digits))
    if (Math.fround(shortest) === x) return shortText(shortest, c, 9)
  }
  return shortText(Number.isFinite(x) ? Number(x.toPrecision(9)) : x, c, 9)
}

/** The same as ToString(format). The generator has checked the format. */
export function numberText(x, format, c = culture) {
  const other = typeof x === 'number' && special(x, c)
  if (other) return other
  const kind = /^[a-z]\d*$/i.test(format) ? format[0].toUpperCase() : ''
  const precision = format.length > 1 ? Number(format.slice(1)) : undefined
  switch (kind) {
    case 'D':
      return (x < 0 ? c.minus : '') + String(x < 0 ? -x : x).padStart(precision ?? 0, '0')
    case 'X': {
      const text = x.toString(16).padStart(precision ?? 0, '0')
      return format[0] === 'X' ? text.toUpperCase() : text
    }
    case 'F': {
      const [negative, whole, fraction] = digitsOf(x, precision ?? c.n.digits)
      return (negative ? c.minus : '') + whole + (fraction && c.point + fraction)
    }
    case 'N':
    case 'P':
    case 'C': {
      const style = c[kind.toLowerCase()]
      const decimals = precision ?? style.digits
      let [negative, whole, fraction] = digitsOf(x, kind === 'P' ? decimals + 2 : decimals)
      if (kind === 'P') {
        whole = (whole + fraction.slice(0, 2)).replace(/^0+(?=\d)/, '')
        fraction = fraction.slice(2)
      }
      const text = grouped(whole, style.sizes, style.group) + (fraction && style.point + fraction)
      return (negative ? style.negative : style.positive).replace('n', () => text)
    }
  }
  return customText(x, format, c)
}

/** A format such as #,##0.00 kr. */
function customText(x, format, c) {
  const [, before, pattern, after] = /^((?:[^#0.,]|'[^']*')*)([#0.,]*)(.*)$/.exec(format)
  const literal = text => text.replace(/'([^']*)'|\\(.)/g, (_, quoted, escaped) => quoted ?? escaped).replace('%', () => '%')
  const isNegative = typeof x === 'number' && (x < 0 || Object.is(x, -0))
  if (typeof x === 'number') x = decimal(significant(x))
  else if (typeof x === 'bigint') x = new Decimal(x, 0)
  if (/%/.test(before + after)) x = x.scale >= 2 ? new Decimal(x.digits, x.scale - 2) : new Decimal(x.digits * power(2 - x.scale), 0)
  const [left, right = ''] = pattern.split('.')
  let [negative, whole, fraction] = digitsOf(x, right.length)
  const least = right.lastIndexOf('0') + 1
  fraction = fraction.slice(0, least) + fraction.slice(least).replace(/0+$/, '')
  const places = left.replaceAll(',', '')
  whole = whole.replace(/^0+/, '').padStart(places.includes('0') ? places.length - places.indexOf('0') : 0, '0')
  if (left.includes(',')) whole = grouped(whole, c.n.sizes, c.n.group)
  return (negative || isNegative ? c.minus : '') + literal(before) + whole + (fraction && c.point + fraction) + literal(after)
}

// ---- Dates and times

const second = 10_000_000n
const minute = 60n * second
const hour = 60n * minute
export const day = 24n * hour
const epoch = 719162
const pad = (x, length = 2) => String(x).padStart(length, '0')

/** The day number of a DateOnly. */
export function date(year, month, dayOfMonth) {
  const js = new Date(0)
  js.setUTCFullYear(year, month - 1, dayOfMonth)
  if (year < 1 || year > 9999 || js.getUTCMonth() !== month - 1 || js.getUTCDate() !== dayOfMonth) {
    fail('ArgumentOutOfRangeException', 'Year, Month, and Day parameters describe an un-representable DateTime.')
  }
  return js.getTime() / 86400000 + epoch
}

const js = number => new Date((number - epoch) * 86400000)
export const year = number => js(number).getUTCFullYear()
export const month = number => js(number).getUTCMonth() + 1
export const dayOfMonth = number => js(number).getUTCDate()
export const dayOfWeek = number => (number + 1) % 7
export const dayOfYear = number => number - date(year(number), 1, 1) + 1
export const daysInMonth = (year, month) => new Date(Date.UTC(2000 + (year % 400), month, 0)).getUTCDate()

export function addMonths(number, months) {
  const total = year(number) * 12 + month(number) - 1 + months
  const [y, m] = [Math.floor(total / 12), total % 12 + 1]
  return date(y, m, Math.min(dayOfMonth(number), daysInMonth(y, m)))
}

/** The day number of a DateTime, and its time as ticks. */
export const dateOf = ticks => Number(ticks / day)
export const timeOf = ticks => ticks % day
export const midnight = number => BigInt(number) * day
/** Does something with the date in a DateTime, and keeps the time. */
export const withDate = (ticks, change) => midnight(change(dateOf(ticks))) + timeOf(ticks)

export const time = (hours, minutes, seconds = 0, milliseconds = 0) =>
  BigInt(hours) * hour + BigInt(minutes) * minute + BigInt(seconds) * second + BigInt(milliseconds) * 10000n
export const hours = ticks => Number(ticks / hour % 24n)
export const minutes = ticks => Number(ticks / minute % 60n)
export const seconds = ticks => Number(ticks / second % 60n)
export const milliseconds = ticks => Number(ticks / 10000n % 1000n)
/** Ticks for a number of days, hours and so on. */
export const span = (x, unit) => {
  const whole = Math.trunc(x)
  return BigInt(whole) * BigInt(unit) + BigInt(Math.trunc((x - whole) * unit))
}

function longPattern(letter, d) {
  switch (letter) {
    case 'f': return `${d.D} ${d.t}`
    case 'F': return `${d.D} ${d.T}`
    case 'g': return `${d.d} ${d.t}`
    case 'G': return `${d.d} ${d.T}`
    case 'm': return d.M
    case 'y': return d.Y
    case 's': return "yyyy'-'MM'-'dd'T'HH':'mm':'ss"
    default: return d[letter]
  }
}

/** The same as ToString(format) for a DateTime. */
export function dateText(ticks, format, c = culture, offset = null) {
  const d = c.dates
  const pattern = format.length === 1 ? longPattern(format, d) : format
  const number = dateOf(ticks)
  // Some languages write a month in another way together with a day.
  const inDate = /(^|[^d'])d{1,2}([^d]|$)/.test(pattern.replace(/'[^']*'|\\./g, ''))
  const signed = offset < 0 ? '-' : '+'
  return pattern.replace(/'([^']*)'|"([^"]*)"|\\(.)|%(?=.)|d+|M+|y+|H+|h+|m+|s+|f+|t+|z+|[/:]/g, (part, single, double, escaped) => {
    const quoted = single ?? double ?? escaped
    if (quoted !== undefined) return quoted
    const n = part.length
    switch (part[0]) {
      case '%': return ''
      case 'd': return n < 3 ? pad(dayOfMonth(number), n) : (n === 3 ? d.shortDays : d.days)[dayOfWeek(number)]
      case 'M': return n < 3 ? pad(month(number), n)
        : (n === 3 ? (inDate && d.shortGenitive) || d.shortMonths : (inDate && d.genitive) || d.months)[month(number) - 1]
      case 'y': return n < 3 ? pad(year(number) % 100, n) : pad(year(number), n)
      case 'H': return pad(hours(ticks), Math.min(n, 2))
      case 'h': return pad(hours(ticks) % 12 || 12, Math.min(n, 2))
      case 'm': return pad(minutes(ticks), Math.min(n, 2))
      case 's': return pad(seconds(ticks), Math.min(n, 2))
      case 'f': return pad(ticks % second, 7).slice(0, n)
      case 't': return (hours(ticks) < 12 ? d.am : d.pm).slice(0, n === 1 ? 1 : undefined)
      case 'z': {
        const size = Math.abs(offset)
        return signed + pad(Math.trunc(size / 60), Math.min(n, 2)) + (n > 2 ? d.time + pad(size % 60) : '')
      }
      case '/': return d.date
      default: return d.time
    }
  })
}

export const spanText = ticks => {
  const size = abs(ticks)
  const rest = size % second
  return `${ticks < 0n ? '-' : ''}${size >= day ? `${size / day}.` : ''}${pad(hours(size))}:${pad(minutes(size))}:${pad(seconds(size))}`
    + (rest > 0n ? `.${pad(rest, 7)}` : '')
}

// ---- Text

/** Letters without case, as OrdinalIgnoreCase compares them. */
export const upper = text => changeCase(text, 'toUpperCase')
export const lower = text => changeCase(text, 'toLowerCase')
const changeCase = (text, method) => {
  const changed = text[method]()
  // .NET never makes a letter into two.
  return changed.length === text.length && !text.includes('ß') ? changed
    : [...text].map(c => (c[method]().length === c.length ? c[method]() : c)).join('')
}

const ignores = comparison => comparison % 2 === 1
const both = (a, b, comparison) => ignores(comparison) ? [upper(a), upper(b)] : [a, b]

export const contains = (a, b, comparison) => { const [x, y] = both(a, b, comparison); return x.includes(y) }
export const startsWith = (a, b, comparison) => { const [x, y] = both(a, b, comparison); return x.startsWith(y) }
export const endsWith = (a, b, comparison) => { const [x, y] = both(a, b, comparison); return x.endsWith(y) }
export const indexOf = (a, b, comparison) => { const [x, y] = both(a, b, comparison); return x.indexOf(y) }
export const textEquals = (a, b, comparison) => a == null || b == null ? a === b : both(a, b, comparison).every((x, _, [y]) => x === y)

export function compareText(a, b, comparison = 0) {
  if (a == null || b == null) return compare(a == null ? null : 1, b == null ? null : 1)
  if (comparison < 4) return collator.compare(...both(a, b, comparison))
  const [x, y] = both(a, b, comparison)
  return compare(x, y)
}

const cut = (text, start, end) => {
  if (start < 0 || end < start || end > text.length) {
    fail('ArgumentOutOfRangeException', 'Index and length must refer to a location within the string.')
  }
  return text.slice(start, end)
}
export const substring = (text, start, length = text.length - start) => cut(text, start, start + length)
export const removeText = (text, start, length = text.length - start) => cut(text, 0, start) + cut(text, start + length, text.length)
export const insertText = (text, start, value) => cut(text, 0, start) + value + cut(text, start, text.length)

export function split(text, separators, options = 0) {
  const by = [separators ?? []].flat().filter(s => s !== '')
  let parts = [text]
  if (by.length > 0) {
    const escape = s => s.replace(/[\\^$.*+?()[\]{}|]/g, '\\$&')
    parts = text.split(new RegExp(by.map(escape).join('|'), 'u'))
  } else if (separators == null || Array.isArray(separators)) parts = text.split(/\s/)
  if (options & 2) parts = parts.map(p => p.trim())
  return options & 1 ? parts.filter(p => p !== '') : parts
}

export function trimText(text, characters, start, end) {
  const all = [characters].flat()
  let from = 0
  let to = text.length
  const extra = c => (all.length > 0 ? all.includes(c) : /\s/.test(c))
  while (start && from < to && extra(text[from])) from++
  while (end && to > from && extra(text[to - 1])) to--
  return text.slice(from, to)
}

export const isBlank = text => text == null || text.trim() === ''
export const join = (separator, items, text) => [...items].map(x => (x == null ? '' : text ? text(x) : x)).join(separator)
export const isLetter = c => /^\p{L}$/u.test(c)
export const isDigit = c => /^\p{Nd}$/u.test(c)
export const isUpper = c => /^\p{Lu}$/u.test(c)
export const isLower = c => /^\p{Ll}$/u.test(c)
export const align_ = (text, width) => width < 0 ? text.padEnd(-width) : text.padStart(width)

// ---- Values

export const maybe = (value, change) => value == null ? null : change(value)
export const lift = (a, b, combine) => a == null || b == null ? null : combine(a, b)
export const liftTest = (a, b, test) => a != null && b != null && test(a, b)
export const notNull = value => value ?? fail('InvalidOperationException', 'Nullable object must have a value.')
export const noMatch = () => fail('SwitchExpressionException', 'Non-exhaustive switch expression failed to match its input.')
export const delay = milliseconds => new Promise(done => setTimeout(done, milliseconds))

/** Waits for all of them, also when one fails. Then it is the first error that counts. */
export async function whenAll(tasks) {
  const errors = []
  const results = await Promise.all(Array.from(tasks, async task => {
    try {
      return await task
    } catch (error) {
      errors.push(error)
    }
  }))
  if (errors.length > 0) throw errors[0]
  return results
}

export const raise = error => { throw error }
export const error = (type, message) => Object.assign(new Error(message ?? `Exception of type '${type}' was thrown.`), { name: type })

/** Compares numbers, strings by their characters, and what may be null. */
export const compare = (a, b) => a === b ? 0 : a == null ? -1 : b == null ? 1 : a < b ? -1 : a > b ? 1
  : Number.isNaN(a) ? (Number.isNaN(b) ? 0 : -1) : 1
export const equals = (a, b) => a === b || (a !== a && b !== b)

/** A key for what has several parts, such as a record. */
export const key = parts => JSON.stringify(parts, (_, x) => typeof x === 'bigint' ? `${x}n` : x)

const outside = () => fail('ArgumentOutOfRangeException', 'Index was out of range. Must be non-negative and less than the size of the collection.')

export function at(list, index, fromEnd) {
  const i = fromEnd ? list.length - index : index
  if (i < 0 || i >= list.length) outside()
  return list[i]
}

export function setAt(list, index, value, fromEnd) {
  const i = fromEnd ? list.length - index : index
  if (i < 0 || i >= list.length) outside()
  return (list[i] = value)
}

export function slice(list, start, startFromEnd, end, endFromEnd) {
  const from = startFromEnd ? list.length - start : start
  const to = endFromEnd ? list.length - end : end
  if (from < 0 || to < from || to > list.length) outside()
  return list.slice(from, to)
}

// ---- Collections

export const array = (length, value) => new Array(length).fill(value)
export const count = items => items.length ?? items.size ?? [...items].length

export function indexOfItem(list, item, same) {
  return list.findIndex(x => same(x, item))
}

export function remove(list, item, same) {
  const index = indexOfItem(list, item, same)
  if (index >= 0) list.splice(index, 1)
  return index >= 0
}

export function removeAll(list, test) {
  const before = list.length
  const kept = list.filter(x => !test(x))
  list.splice(0, before, ...kept)
  return before - kept.length
}

export function insert(list, index, ...items) {
  if (index < 0 || index > list.length) outside()
  list.splice(index, 0, ...items)
}

export function removeRange(list, index, length = 1) {
  if (index < 0 || length < 0 || index + length > list.length) outside()
  list.splice(index, length)
}

export function get(map, key) {
  if (!map.has(key)) fail('KeyNotFoundException', `The given key '${key}' was not present in the dictionary.`)
  return map.get(key)
}

export function addKey(map, key, value) {
  if (map.has(key)) fail('ArgumentException', `An item with the same key has already been added. Key: ${key}`)
  map.set(key, value)
}

export const setKey = (map, key, value) => { map.set(key, value); return value }
export const addItem = (set, item) => !set.has(item) && !!set.add(item)

// ---- LINQ. What gives a sequence starts over each time it is gone through, and does nothing before that.

const sequence = make => ({ [Symbol.iterator]: make })
const none = () => fail('InvalidOperationException', 'Sequence contains no elements')
const noMatching = () => fail('InvalidOperationException', 'Sequence contains no matching element')

export const where = (items, test) => sequence(function* () { let i = 0; for (const x of items) if (test(x, i++)) yield x })
export const select = (items, change) => sequence(function* () { let i = 0; for (const x of items) yield change(x, i++) })
export const selectMany = (items, change) => sequence(function* () { let i = 0; for (const x of items) yield* change(x, i++) })
export const take = (items, n) => sequence(function* () { if (n > 0) for (const x of items) { yield x; if (--n <= 0) return } })
export const skip = (items, n) => sequence(function* () { let i = 0; for (const x of items) if (i++ >= n) yield x })
export const takeWhile = (items, test) => sequence(function* () { let i = 0; for (const x of items) { if (!test(x, i++)) return; yield x } })
export const skipWhile = (items, test) => sequence(function* () {
  let i = 0
  let skipping = true
  for (const x of items) if (!(skipping &&= test(x, i++))) yield x
})
export const takeLast = (items, n) => sequence(function* () { yield* n > 0 ? [...items].slice(-n) : [] })
export const skipLast = (items, n) => sequence(function* () { yield* n > 0 ? [...items].slice(0, -n) : items })
export const concat = (a, b) => sequence(function* () { yield* a; yield* b })
export const reverse = items => sequence(function* () { yield* [...items].reverse() })
export const zip = (a, b, combine = (x, y) => [x, y]) => sequence(function* () {
  const other = b[Symbol.iterator]()
  for (const x of a) {
    const { done, value } = other.next()
    if (done) return
    yield combine(x, value)
  }
})
export const index = items => sequence(function* () { let i = 0; for (const x of items) yield [i++, x] })
export const defaultIfEmpty = (items, value) => sequence(function* () { const all = [...items]; yield* all.length > 0 ? all : [value] })
export const range = (start, length) => {
  if (length < 0) outside()
  return sequence(function* () { for (let i = 0; i < length; i++) yield start + i })
}
export const repeat = (value, length) => sequence(function* () { for (let i = 0; i < length; i++) yield value })
export const chunk = (items, size) => sequence(function* () {
  const all = [...items]
  for (let i = 0; i < all.length; i += size) yield all.slice(i, i + size)
})

const same = x => x
export const distinct = (items, key = same) => sequence(function* () {
  const seen = new Set()
  for (const x of items) if (addItem(seen, key(x))) yield x
})
export const union = (a, b, key) => distinct(concat(a, b), key)
export const except = (a, b, key = same) => sequence(function* () {
  const seen = new Set([...b].map(key))
  for (const x of a) if (addItem(seen, key(x))) yield x
})
export const intersect = (a, b, key = same) => sequence(function* () {
  const wanted = new Set([...b].map(key))
  for (const x of a) if (wanted.delete(key(x))) yield x
})

/** Sorts by the first comparison that tells a difference. */
function sorted(items, orders) {
  const result = sequence(function* () {
    const rows = [...items].map(x => [x, orders.map(o => o.key(x))])
    yield* rows.sort(([, a], [, b]) => {
      for (let i = 0; i < orders.length; i++) {
        const order = orders[i].compare(a[i], b[i])
        if (order !== 0) return orders[i].descending ? -order : order
      }
      return 0
    }).map(([x]) => x)
  })
  return Object.assign(result, { items, orders })
}
export const orderBy = (items, key, compare, descending) => sorted(items, [{ key, compare, descending }])
export const thenBy = ({ items, orders }, key, compare, descending) => sorted(items, [...orders, { key, compare, descending }])

export const groupBy = (items, key, id = same, value = same) => sequence(function* () {
  const groups = new Map()
  for (const x of items) {
    const k = key(x)
    let group = groups.get(id(k))
    if (!group) groups.set(id(k), group = Object.assign([], { key: k }))
    group.push(value(x))
  }
  yield* groups.values()
})

export function toMap(items, key, value = same) {
  const map = new Map()
  for (const x of items) addKey(map, key(x), value(x))
  return map
}

export function first(items, test, otherwise) {
  for (const x of items) if (!test || test(x)) return x
  return otherwise ? otherwise() : test ? noMatching() : none()
}

export function last(items, test, otherwise) {
  const all = [...(test ? where(items, test) : items)]
  return all.length > 0 ? all[all.length - 1] : otherwise ? otherwise() : test ? noMatching() : none()
}

export function single(items, test, otherwise) {
  const all = [...(test ? where(items, test) : items)]
  if (all.length > 1) fail('InvalidOperationException', `Sequence contains more than one ${test ? 'matching ' : ''}element`)
  return all.length > 0 ? all[0] : otherwise ? otherwise() : test ? noMatching() : none()
}

export function elementAt(items, index, otherwise) {
  const all = [...items]
  return index >= 0 && index < all.length ? all[index] : otherwise ? otherwise() : outside()
}

export function any(items, test) {
  for (const x of items) if (!test || test(x)) return true
  return false
}
export function all(items, test) {
  for (const x of items) if (!test(x)) return false
  return true
}
export const countWhere = (items, test) => { let n = 0; for (const x of items) if (test(x)) n++; return n }
export const has = (items, item, same) => any(items, x => same(x, item))
export const aggregate = (items, seed, combine, result = same) => { for (const x of items) seed = combine(seed, x); return result(seed) }
export function aggregateFirst(items, combine) {
  const [head, ...rest] = items
  return rest.length === 0 && count(items) === 0 ? none() : rest.reduce((a, b) => combine(a, b), head)
}
export const sum = (items, zero, add, value = same) => {
  let total = zero
  for (const x of items) { const v = value(x); if (v != null) total = add(total, v) }
  return total
}

/** The least item, or the greatest when sign is -1. */
export function extreme(items, sign, compare, value = same, nullable = false) {
  let found
  let empty = true
  for (const x of items) {
    const v = value(x)
    if (v == null) continue
    if (empty || compare(v, found) * sign < 0) found = v
    empty = false
  }
  return empty ? (nullable ? null : none()) : found
}

export function extremeBy(items, sign, compare, key, nullable) {
  let found
  let best
  let empty = true
  for (const x of items) {
    const k = key(x)
    if (empty || (k != null && (best == null || compare(k, best) * sign < 0))) [found, best] = [x, k]
    empty = false
  }
  return empty ? (nullable ? null : none()) : found
}

export function average(items, zero, add, divide, value = same, nullable = false) {
  const all = [...items].map(value).filter(x => x != null)
  return all.length === 0 ? (nullable ? null : none()) : divide(all.reduce(add, zero), all.length)
}

export const sequenceEqual = (a, b, same) => {
  const [x, y] = [[...a], [...b]]
  return x.length === y.length && x.every((item, i) => same(item, y[i]))
}
