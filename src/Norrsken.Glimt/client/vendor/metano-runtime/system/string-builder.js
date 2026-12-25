import { ArgumentOutOfRangeException } from "./exceptions/index.js";
/**
 * `System.Text.StringBuilder`: a mutable text. Every mutator returns the builder, so calls
 * chain as they do in C#. `AppendLine` adds `\n` (`Environment.NewLine` on Unix); an index
 * or count outside the text throws `ArgumentOutOfRangeException`.
 */
export class StringBuilder {
    text;
    constructor(initial) {
        this.text = initial ?? "";
    }
    /** The number of characters; assigning truncates, or pads with NUL characters. */
    get length() {
        return this.text.length;
    }
    set length(value) {
        if (value < 0) {
            throw new ArgumentOutOfRangeException("value", value, "Length cannot be less than zero.");
        }
        this.text =
            value <= this.text.length
                ? this.text.slice(0, value)
                : this.text + "\0".repeat(value - this.text.length);
    }
    /** `Append(value)`: `null` appends nothing. */
    append(value) {
        this.text += value ?? "";
        return this;
    }
    /** `Append(char, repeatCount)`. */
    appendRepeated(value, repeatCount) {
        if (repeatCount < 0) {
            throw new ArgumentOutOfRangeException("repeatCount", repeatCount, `repeatCount ('${repeatCount}') must be a non-negative value.`);
        }
        this.text += value.repeat(repeatCount);
        return this;
    }
    /** `AppendLine(value)`. */
    appendLine(value) {
        this.text += `${value ?? ""}\n`;
        return this;
    }
    /** `Clear()`. */
    clear() {
        this.text = "";
        return this;
    }
    /** `Insert(index, value)`. */
    insert(index, value) {
        requireInRange(index, 0, this.text.length, "index");
        this.text = this.text.slice(0, index) + (value ?? "") + this.text.slice(index);
        return this;
    }
    /** `Remove(startIndex, length)`. */
    remove(startIndex, length) {
        requireInRange(length, 0, this.text.length, "length");
        requireInRange(startIndex, 0, this.text.length - length, "startIndex");
        this.text = this.text.slice(0, startIndex) + this.text.slice(startIndex + length);
        return this;
    }
    /** `Replace(oldValue, newValue)`: every occurrence, literally. */
    replace(oldValue, newValue) {
        if (oldValue === "") {
            throw new ArgumentOutOfRangeException("oldValue", oldValue, "The value cannot be empty.");
        }
        this.text = this.text.split(oldValue).join(newValue ?? "");
        return this;
    }
    /** `ToString()`. */
    toString() {
        return this.text;
    }
    /** `ToString(startIndex, length)`. */
    toSubstring(startIndex, length) {
        requireInRange(length, 0, this.text.length, "length");
        requireInRange(startIndex, 0, this.text.length - length, "startIndex");
        return this.text.slice(startIndex, startIndex + length);
    }
}
const INDEX_AT_MOST_COUNT_MESSAGE = "Index was out of range. Must be non-negative and less than or equal to the size of the collection.";
/** An index or length outside the text. */
function requireInRange(value, min, max, parameter) {
    if (value < min || value > max) {
        throw new ArgumentOutOfRangeException(parameter, undefined, INDEX_AT_MOST_COUNT_MESSAGE);
    }
}
