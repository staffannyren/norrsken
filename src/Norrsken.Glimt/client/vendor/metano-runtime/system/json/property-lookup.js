import { ordinalIgnoreCaseKeyOf } from "./ordinal-ignore-case.js";
/**
 * How the properties of a contract find their JSON values: by their exact
 * JSON name, or, under `propertyNameCaseInsensitive`, ignoring case
 * (FR-048).
 */
export function propertyLookupPlanOf(properties, readOptions) {
    return readOptions?.propertyNameCaseInsensitive
        ? caseInsensitiveLookupPlan(properties)
        : exactLookup;
}
function exactLookup(raw, metadataKey) {
    return (property) => (property.json === metadataKey ? undefined : raw[property.json]);
}
/**
 * Every key that matches a property like `OrdinalIgnoreCase`, applied in
 * document order, so that the last match wins (measured).
 */
function caseInsensitiveLookupPlan(properties) {
    const propertiesByKey = new Map(properties.map((property) => [ordinalIgnoreCaseKeyOf(property.json), property]));
    return (raw, metadataKey) => {
        const values = new Map();
        const dataEntries = Object.entries(raw).filter(([key]) => key !== metadataKey);
        for (const [key, value] of dataEntries) {
            const property = propertiesByKey.get(ordinalIgnoreCaseKeyOf(key));
            if (property) {
                values.set(property, value);
            }
        }
        return (property) => values.get(property);
    };
}
