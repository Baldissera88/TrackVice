// A small JSON Schema (2020-12 subset) validator for the contract schema: type, enum, const, pattern, maxLength,
// minimum, maximum, maxItems, maxProperties, required, properties, additionalProperties, propertyNames, items, oneOf, $ref.
export function validate(schema, value, root = schema, path = '$') {
  const errs = [];
  const s = schema.$ref ? resolve(root, schema.$ref) : schema;
  const type = v => v === null ? 'null' : Array.isArray(v) ? 'array' : Number.isInteger(v) ? 'integer' : typeof v;
  if (s.oneOf) {
    const ok = s.oneOf.filter(x => validate(x, value, root, path).length === 0).length;
    if (ok !== 1) errs.push(`${path}: oneOf matched ${ok}`);
    return errs;
  }
  if (s.type) {
    const types = [].concat(s.type), tv = type(value);
    if (!types.some(x => x === tv || (x === 'number' && tv === 'integer'))) return [`${path}: type ${tv}, want ${types}`];
  }
  if (s.enum && !s.enum.includes(value)) errs.push(`${path}: not in enum`);
  if ('const' in s && s.const !== value) errs.push(`${path}: const`);
  if (typeof value === 'string') {
    if (s.pattern && !new RegExp(s.pattern).test(value)) errs.push(`${path}: pattern`);
    if (s.maxLength !== undefined && value.length > s.maxLength) errs.push(`${path}: maxLength`);
  }
  if (typeof value === 'number') {
    if (s.minimum !== undefined && value < s.minimum) errs.push(`${path}: minimum`);
    if (s.maximum !== undefined && value > s.maximum) errs.push(`${path}: maximum`);
  }
  if (Array.isArray(value)) {
    if (s.maxItems !== undefined && value.length > s.maxItems) errs.push(`${path}: maxItems`);
    if (s.items) value.forEach((v, i) => errs.push(...validate(s.items, v, root, `${path}[${i}]`)));
  } else if (value && typeof value === 'object') {
    const keys = Object.keys(value);
    if (s.maxProperties !== undefined && keys.length > s.maxProperties) errs.push(`${path}: maxProperties`);
    for (const r of s.required || []) if (!(r in value)) errs.push(`${path}: missing ${r}`);
    for (const k of keys) {
      if (s.propertyNames) errs.push(...validate(s.propertyNames, k, root, `${path}.<${k}>`));
      if (s.properties && k in s.properties) errs.push(...validate(s.properties[k], value[k], root, `${path}.${k}`));
      else if (s.additionalProperties === false) errs.push(`${path}: extra ${k}`);
      else if (typeof s.additionalProperties === 'object') errs.push(...validate(s.additionalProperties, value[k], root, `${path}.${k}`));
    }
  }
  return errs;
}
function resolve(root, ref) { return ref.replace(/^#\//, '').split('/').reduce((o, k) => o[k], root); }
