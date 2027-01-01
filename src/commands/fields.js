// The options of a command as the fields of a form: how the registry describes an option decides what the field takes.
const TYPES = /^(ids?|guid|globalid|string|text|number|boolean|object|url|null|date|as_is|\[.*|\{.*|.*[[{<>"].*)$/i;
const NUMBER = /^\d+(\.\d+)?$/;
/** What a field is, from how the registry describes the option: { required, choices?, yes_no?, number?, text? }. */
export function fieldOf(doc) {
  const d = String(doc ?? ""), bare = d.replace(/\s*\(.*$/, "").trim(), required = !/\?/.test(bare), kind = bare.replace(/\?.*$/, "").trim();
  if (/^boolean$/.test(kind)) return { required, yes_no: true };
  const parts = kind.split("|").map((x) => x.trim()); if (parts.length > 1 && parts.every((x) => /^[\w.-]+( \w+)?$/.test(x) && !TYPES.test(x)) && !(NUMBER.test(parts[0]) && !parts.every((x) => NUMBER.test(x)))) return { required, choices: parts };
  return { required, number: /^(number|mm²?|m|deg|degrees|hours|seconds|metres|m per drawing unit|metres per unit|px per module|ms per frame|position|m\/s|mm .*|0\.\.1|[\d.]+–[\d.]+)$/.test(kind), text: /^(string|text|ids?|guid|date|time|YYYY|HH|ISO|EPSG|url|email|#rrggbb)/i.test(kind) };
}
/** A field's text as the command's own value. Throws when a list or object is not complete. */
export function valueOf(text, field) {
  const t = String(text).trim(); if (t === "") return undefined;
  if (field.yes_no) return t === "yes"; if (field.choices) return NUMBER.test(t) ? +t : t;
  if (/^[[{]/.test(t)) return JSON.parse(t);
  if (!field.text && Number.isFinite(+t)) return +t; if (!field.text && /^(true|false|null)$/.test(t)) return JSON.parse(t); return t;
}
/** A value as the text of its field. */
export const textOf = (v, field) => (v === undefined ? "" : field.yes_no && typeof v === "boolean" ? (v ? "yes" : "no") : typeof v === "string" ? v : JSON.stringify(v));
