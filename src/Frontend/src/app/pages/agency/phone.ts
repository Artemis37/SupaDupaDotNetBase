/** For the `pattern` of an input. Accepts what the Agency service accepts, with an extension such as "x12" or "ext. 12" at the end. */
export const PHONE_PATTERN = String.raw`\s*\+?[\s.\(\)\-]*[0-9][0-9\s.\(\)\-]*(?:([eE][xX][tT]\.?|[xX])\s*[0-9]+\s*)?`;
