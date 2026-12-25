/** A `ValueSpec` carries a `descriptor`; a `TypeSpec` never does. */
export function isValueSpec(spec) {
    return "descriptor" in spec;
}
