const LGV1_MAGIC = [0x4c, 0x47, 0x56, 0x31]; // "LGV1"
const LGPK_MAGIC = [0x4c, 0x47, 0x50, 0x4b]; // "LGPK"
const MAX_DEPTH = 4096;
const MAX_SAFE_VARINT = Number.MAX_SAFE_INTEGER;

class LGValueError extends Error {
  constructor(message) {
    super(message);
    this.name = "LGValueError";
  }
}

class LGPackContainerError extends Error {
  constructor(message) {
    super(message);
    this.name = "LGPackContainerError";
  }
}

class Writer {
  constructor(initialCapacity = 1024) {
    this.bytes = new Uint8Array(initialCapacity);
    this.length = 0;
    this.floatScratch = new ArrayBuffer(8);
    this.floatView = new DataView(this.floatScratch);
    this.floatBytes = new Uint8Array(this.floatScratch);
  }

  ensure(extra) {
    const needed = this.length + extra;
    if (needed <= this.bytes.length) return;
    let capacity = this.bytes.length;
    while (capacity < needed) capacity *= 2;
    const next = new Uint8Array(capacity);
    next.set(this.bytes.subarray(0, this.length));
    this.bytes = next;
  }

  byte(value) {
    this.ensure(1);
    this.bytes[this.length++] = value;
  }

  writeBytes(bytes) {
    this.ensure(bytes.length);
    this.bytes.set(bytes, this.length);
    this.length += bytes.length;
  }

  uvarint(value) {
    if (!Number.isSafeInteger(value) || value < 0) {
      throw new LGValueError(`cannot encode non-negative safe integer varint ${value}`);
    }
    let n = value;
    do {
      let byte = n % 128;
      n = Math.floor(n / 128);
      if (n !== 0) byte |= 0x80;
      this.byte(byte);
    } while (n !== 0);
  }

  float64(value) {
    this.floatView.setFloat64(0, value, true);
    this.writeBytes(this.floatBytes);
  }

  finish() {
    return this.bytes.slice(0, this.length);
  }
}

const textEncoder = new TextEncoder();

function pathChild(path, key) {
  if (typeof key === "number") return `${path}[${key}]`;
  return `${path}.${key}`;
}

function setOwn(target, key, value) {
  Object.defineProperty(target, key, {
    value,
    writable: true,
    enumerable: true,
    configurable: true,
  });
}

function unsupported(type, path) {
  throw new LGValueError(`LGV1 cannot encode ${type} at ${path}`);
}

const surrogatePattern = /[\ud800-\udfff]/;
function requireWellFormedUtf16(text, path) {
  // Fast path: almost all JSON strings contain no surrogate code units.
  if (!surrogatePattern.test(text)) return;
  for (let i = 0; i < text.length; i++) {
    const code = text.charCodeAt(i);
    if (code >= 0xd800 && code <= 0xdbff) {
      const next = text.charCodeAt(i + 1);
      if (!(next >= 0xdc00 && next <= 0xdfff)) {
        throw new LGValueError(`LGV1 cannot encode an unpaired high surrogate at ${path}`);
      }
      i++;
    } else if (code >= 0xdc00 && code <= 0xdfff) {
      throw new LGValueError(`LGV1 cannot encode an unpaired low surrogate at ${path}`);
    }
  }
}

function snapshotAndCollect(value, intern, active, path, depth) {
  if (depth > MAX_DEPTH) throw new LGValueError(`LGV1 value is nested too deeply at ${path}`);
  if (value === null) return null;
  const type = typeof value;
  if (type === "boolean") return value;
  if (type === "number") {
    if (!Number.isFinite(value)) throw new LGValueError(`LGV1 cannot encode non-finite number at ${path}`);
    return value;
  }
  if (type === "string") {
    intern(value, path);
    return value;
  }
  if (type === "undefined" || type === "function" || type === "symbol" || type === "bigint") {
    unsupported(type, path);
  }
  if (type !== "object") unsupported(type, path);

  if (active.has(value)) throw new LGValueError(`LGV1 cannot encode cyclic object at ${path}`);
  active.add(value);
  try {
    if (Array.isArray(value)) {
      for (let i = 0; i < value.length; i++) {
        snapshotAndCollect(value[i], intern, active, pathChild(path, i), depth + 1);
      }
      return value;
    }

    const enumerableSymbols = Object.getOwnPropertySymbols(value).filter((symbol) =>
      Object.prototype.propertyIsEnumerable.call(value, symbol),
    );
    if (enumerableSymbols.length) unsupported("symbol-keyed object", path);

    const keys = Object.keys(value).sort();
    for (const key of keys) {
      intern(key, pathChild(path, key));
      snapshotAndCollect(value[key], intern, active, pathChild(path, key), depth + 1);
    }
    return value;
  } finally {
    active.delete(value);
  }
}

function zigzagEncode32(value) {
  return ((value << 1) ^ (value >> 31)) >>> 0;
}

function zigzagDecode32(value) {
  return ((value >>> 1) ^ -(value & 1)) | 0;
}

function writeTaggedValue(value, writer, stringIndex) {
  if (value === null) {
    writer.byte(0);
    return;
  }
  const type = typeof value;
  if (type === "boolean") {
    writer.byte(value ? 2 : 1);
    return;
  }
  if (type === "number") {
    if (Number.isInteger(value) && value >= -2147483648 && value <= 2147483647) {
      writer.byte(7);
      writer.uvarint(zigzagEncode32(value));
    } else {
      writer.byte(3);
      writer.float64(value);
    }
    return;
  }
  if (type === "string") {
    writer.byte(4);
    const index = stringIndex.get(value);
    if (index === undefined) throw new LGValueError("internal error: string missing from string table");
    writer.uvarint(index);
    return;
  }
  if (Array.isArray(value)) {
    writer.byte(5);
    writer.uvarint(value.length);
    for (const child of value) writeTaggedValue(child, writer, stringIndex);
    return;
  }
  if (type === "object") {
    writer.byte(6);
    const keys = Object.keys(value).sort();
    writer.uvarint(keys.length);
    for (const key of keys) {
      const index = stringIndex.get(key);
      if (index === undefined) throw new LGValueError("internal error: object key missing from string table");
      writer.uvarint(index);
      writeTaggedValue(value[key], writer, stringIndex);
    }
    return;
  }
  throw new LGValueError(`internal error: unsupported value type ${type}`);
}

/**
 * Encode a JSON-like value in the deterministic canonical LGV1 binary form.
 * Accepted values are null, booleans, finite numbers, strings, arrays, and
 * objects with string keys. Object keys are emitted in sorted order.
 *
 * @param {*} value
 * @returns {Uint8Array}
 */
function encode(value) {
  const strings = [];
  const stringIndex = new Map();
  const intern = (text, path = "$") => {
    if (!stringIndex.has(text)) {
      requireWellFormedUtf16(text, path);
      stringIndex.set(text, strings.length);
      strings.push(text);
    }
  };

  const snapshot = snapshotAndCollect(value, intern, new Set(), "$", 0);
  const encodedStrings = strings.map((text) => textEncoder.encode(text));

  let totalStringBytes = 0;
  for (const bytes of encodedStrings) totalStringBytes += bytes.length;
  const writer = new Writer(64 + totalStringBytes * 2);
  for (const byte of LGV1_MAGIC) writer.byte(byte);
  writer.uvarint(encodedStrings.length);
  for (const bytes of encodedStrings) {
    writer.uvarint(bytes.length);
    writer.writeBytes(bytes);
  }
  writeTaggedValue(snapshot, writer, stringIndex);
  return writer.finish();
}

function asBytes(bytes, label = "bytes") {
  if (bytes instanceof Uint8Array) return bytes;
  if (bytes instanceof ArrayBuffer) return new Uint8Array(bytes);
  if (ArrayBuffer.isView(bytes)) return new Uint8Array(bytes.buffer, bytes.byteOffset, bytes.byteLength);
  throw new LGValueError(`${label} must be a Uint8Array, Buffer, ArrayBuffer, or ArrayBuffer view`);
}

class Reader {
  constructor(bytes) {
    this.bytes = bytes;
    this.offset = 0;
    this.textDecoder = new TextDecoder("utf-8", { fatal: true });
    this.floatScratch = new ArrayBuffer(8);
    this.floatScratchBytes = new Uint8Array(this.floatScratch);
    this.floatScratchView = new DataView(this.floatScratch);
  }

  remaining() {
    return this.bytes.length - this.offset;
  }

  require(count, what) {
    if (this.remaining() < count) throw new LGValueError(`LGV1 truncated while reading ${what}`);
  }

  byte(what) {
    this.require(1, what);
    return this.bytes[this.offset++];
  }

  uvarint(what) {
    let result = 0;
    let shift = 0;
    let byteCount = 0;
    for (;;) {
      const byte = this.byte(what);
      byteCount++;
      result += (byte & 0x7f) * 2 ** shift;
      if (!Number.isSafeInteger(result) || result > MAX_SAFE_VARINT) {
        throw new LGValueError(`LGV1 varint for ${what} exceeds the safe integer range`);
      }
      if ((byte & 0x80) === 0) {
        if (byteCount > 1 && byte === 0) throw new LGValueError(`LGV1 non-canonical varint for ${what}`);
        return result;
      }
      shift += 7;
      if (shift > 63) throw new LGValueError(`LGV1 varint for ${what} is too long`);
    }
  }

  float64() {
    this.require(8, "float64");
    for (let i = 0; i < 8; i++) this.floatScratchBytes[i] = this.bytes[this.offset + i];
    const value = this.floatScratchView.getFloat64(0, true);
    this.offset += 8;
    return value;
  }

  utf8(length, what) {
    this.require(length, what);
    const bytes = this.bytes.subarray(this.offset, this.offset + length);
    this.offset += length;
    try {
      return this.textDecoder.decode(bytes);
    } catch {
      throw new LGValueError(`LGV1 invalid UTF-8 in ${what}`);
    }
  }
}

/**
 * Decode an LGV1 payload. The decoder is strict: it rejects bad magic,
 * malformed/non-canonical varints, invalid UTF-8, duplicate string-table
 * entries, unsorted or duplicate object keys, truncation, and trailing bytes.
 *
 * @param {Uint8Array|Buffer|ArrayBuffer} input
 */
function decode(input) {
  const bytes = asBytes(input);
  const reader = new Reader(bytes);
  reader.require(4, "magic");
  for (let i = 0; i < 4; i++) {
    if (reader.bytes[reader.offset++] !== LGV1_MAGIC[i]) throw new LGValueError("LGV1 bad magic");
  }

  const stringCount = reader.uvarint("string table count");
  if (stringCount > reader.remaining()) throw new LGValueError("LGV1 truncated string table");
  const strings = new Array(stringCount);
  const seenStrings = new Set();
  for (let i = 0; i < stringCount; i++) {
    const length = reader.uvarint(`string table entry ${i} length`);
    const text = reader.utf8(length, `string table entry ${i}`);
    if (seenStrings.has(text)) throw new LGValueError(`LGV1 duplicate string table entry ${JSON.stringify(text)}`);
    seenStrings.add(text);
    strings[i] = text;
  }

  const stringUsed = new Uint8Array(stringCount);
  let firstUseCount = 0;
  const useString = (index, what) => {
    if (index >= stringCount) throw new LGValueError(`LGV1 string table index ${index} out of range for ${what}`);
    if (!stringUsed[index]) {
      if (index !== firstUseCount) throw new LGValueError(`LGV1 string table entries are not in first-use order at ${what}`);
      stringUsed[index] = 1;
      firstUseCount++;
    }
    return strings[index];
  };

  const readValue = (depth) => {
    if (depth > MAX_DEPTH) throw new LGValueError("LGV1 value is nested too deeply");
    const tag = reader.byte("value tag");
    if (tag === 0) return null;
    if (tag === 1) return false;
    if (tag === 2) return true;
    if (tag === 3) {
      const value = reader.float64();
      if (!Number.isFinite(value)) throw new LGValueError("LGV1 non-finite float64 value");
      return value;
    }
    if (tag === 4) {
      const index = reader.uvarint("string table index");
      return useString(index, "string value");
    }
    if (tag === 5) {
      const length = reader.uvarint("array length");
      if (length > reader.remaining()) throw new LGValueError("LGV1 array length exceeds remaining payload");
      const out = new Array(length);
      for (let i = 0; i < length; i++) out[i] = readValue(depth + 1);
      return out;
    }
    if (tag === 6) {
      const count = reader.uvarint("object entry count");
      if (count > reader.remaining()) throw new LGValueError("LGV1 object entry count exceeds remaining payload");
      const out = {};
      let previousKey = null;
      for (let i = 0; i < count; i++) {
        const keyIndex = reader.uvarint("object key string table index");
        const key = useString(keyIndex, "object key");
        if (previousKey !== null && key <= previousKey) {
          throw new LGValueError("LGV1 object keys are duplicate or not in canonical sorted order");
        }
        previousKey = key;
        const child = readValue(depth + 1);
        if (key === "__proto__") setOwn(out, key, child);
        else out[key] = child;
      }
      return out;
    }
    if (tag === 7) {
      const encodedInteger = reader.uvarint("zigzag integer");
      if (encodedInteger > 0xffffffff) throw new LGValueError("LGV1 integer is outside the signed 32-bit range");
      return zigzagDecode32(encodedInteger);
    }
    throw new LGValueError(`LGV1 unknown value tag ${tag}`);
  };

  const value = readValue(0);
  if (firstUseCount !== stringCount) throw new LGValueError("LGV1 string table contains unused entries");
  if (reader.offset !== bytes.length) {
    throw new LGValueError(`LGV1 has ${bytes.length - reader.offset} trailing byte(s)`);
  }
  return value;
}

function sameNumber(a, b) {
  // JSON numeric semantics do not distinguish +0 and -0.
  return a === b || (a === 0 && b === 0);
}

/** Semantic equality for JSON-like values, ignoring object key insertion order. */
function canonicalEquals(a, b) {
  if (a === b) return true;
  if (typeof a === "number" && typeof b === "number") return sameNumber(a, b);
  if (a === null || b === null || typeof a !== "object" || typeof b !== "object") return false;
  const aIsArray = Array.isArray(a);
  const bIsArray = Array.isArray(b);
  if (aIsArray !== bIsArray) return false;
  if (aIsArray) {
    if (a.length !== b.length) return false;
    for (let i = 0; i < a.length; i++) if (!canonicalEquals(a[i], b[i])) return false;
    return true;
  }
  const aKeys = Object.keys(a).sort();
  const bKeys = Object.keys(b).sort();
  if (aKeys.length !== bKeys.length) return false;
  for (let i = 0; i < aKeys.length; i++) {
    if (aKeys[i] !== bKeys[i]) return false;
    if (!canonicalEquals(a[aKeys[i]], b[bKeys[i]])) return false;
  }
  return true;
}

/** Return a validated, canonically ordered deep copy of a JSON-like value. */
function canonicalize(value) {
  return decode(encode(value));
}

function validSectionId(id) {
  if (typeof id !== "string" || id.length !== 4) return false;
  for (let i = 0; i < 4; i++) if (id.charCodeAt(i) > 0x7f) return false;
  return true;
}

function normalizeContainerInput(sections) {
  const entries = [];
  const seen = new Set();
  const add = (id, payload) => {
    if (!validSectionId(id)) throw new LGPackContainerError(`LGPK invalid section id ${JSON.stringify(id)}`);
    if (seen.has(id)) throw new LGPackContainerError(`LGPK duplicate section id ${id}`);
    seen.add(id);
    entries.push({ id, payload: asBytes(payload, `${id} payload`) });
  };
  if (Array.isArray(sections)) {
    for (const entry of sections) {
      if (Array.isArray(entry)) add(entry[0], entry[1]);
      else add(entry?.id, entry?.payload);
    }
  } else if (sections && typeof sections === "object") {
    for (const id of Object.keys(sections)) add(id, sections[id]);
  } else {
    throw new LGPackContainerError("LGPK sections must be an object or an array of section entries");
  }
  entries.sort((a, b) => a.id < b.id ? -1 : a.id > b.id ? 1 : 0);
  return entries;
}

/** Encode a canonical LGPK section container. Payloads are opaque bytes; section meaning belongs to the compiler. */
function encodeContainer(sections) {
  const entries = normalizeContainerInput(sections);
  if (entries.length > 0xffff) throw new LGPackContainerError("LGPK cannot contain more than 65535 sections");
  let total = 7;
  for (const entry of entries) {
    if (entry.payload.length > 0xffffffff) throw new LGPackContainerError(`LGPK ${entry.id} payload exceeds u32 length range`);
    total += 8 + entry.payload.length;
  }

  const writer = new Writer(total);
  for (const byte of LGPK_MAGIC) writer.byte(byte);
  writer.byte(1); // container version
  writer.byte(entries.length & 0xff);
  writer.byte((entries.length >>> 8) & 0xff);
  for (const entry of entries) {
    for (const char of entry.id) writer.byte(char.charCodeAt(0));
    const length = entry.payload.length;
    writer.byte(length & 0xff);
    writer.byte((length >>> 8) & 0xff);
    writer.byte((length >>> 16) & 0xff);
    writer.byte((length >>> 24) & 0xff);
    writer.writeBytes(entry.payload);
  }
  return writer.finish();
}

function containerBytes(input) {
  try {
    return asBytes(input, "LGPK bytes");
  } catch (error) {
    if (error instanceof LGValueError) throw new LGPackContainerError(error.message);
    throw error;
  }
}

/** Decode and strictly validate an LGPK section container, returning opaque section payloads in canonical order. */
function decodeContainer(input) {
  const bytes = containerBytes(input);
  if (bytes.length < 7) throw new LGPackContainerError("LGPK truncated header");
  for (let i = 0; i < 4; i++) {
    if (bytes[i] !== LGPK_MAGIC[i]) throw new LGPackContainerError("LGPK bad magic");
  }
  const version = bytes[4];
  if (version !== 1) throw new LGPackContainerError(`LGPK unsupported version ${version}`);
  const sectionCount = bytes[5] | (bytes[6] << 8);

  let offset = 7;
  let previousId = null;
  const sections = [];
  for (let i = 0; i < sectionCount; i++) {
    if (bytes.length - offset < 8) throw new LGPackContainerError("LGPK truncated section header");
    const id = String.fromCharCode(bytes[offset], bytes[offset + 1], bytes[offset + 2], bytes[offset + 3]);
    if (!validSectionId(id)) throw new LGPackContainerError(`LGPK section ${i} id is not ASCII`);
    if (previousId !== null) {
      if (id === previousId) throw new LGPackContainerError(`LGPK duplicate section id ${id}`);
      if (id < previousId) throw new LGPackContainerError("LGPK sections are out of canonical order");
    }
    previousId = id;
    const length =
      bytes[offset + 4] |
      (bytes[offset + 5] << 8) |
      (bytes[offset + 6] << 16) |
      (bytes[offset + 7] << 24);
    const unsignedLength = length >>> 0;
    offset += 8;
    if (bytes.length - offset < unsignedLength) throw new LGPackContainerError(`LGPK truncated ${id} payload`);
    const payload = bytes.subarray(offset, offset + unsignedLength);
    sections.push({ id, length: unsignedLength, payload });
    offset += unsignedLength;
  }
  if (offset !== bytes.length) throw new LGPackContainerError(`LGPK has ${bytes.length - offset} trailing byte(s)`);

  const result = {
    magic: "LGPK",
    version,
    sectionCount,
    sections,
  };
  for (const section of sections) result[section.id] = section.payload;
  return result;
}

export {
  encode,
  decode,
  canonicalEquals,
  canonicalEquals as canonicalEqual,
  canonicalize,
  encodeContainer,
  decodeContainer,
  encodeContainer as encodeLGPK,
  decodeContainer as decodeLGPK,
  LGValueError,
  LGPackContainerError,
};

export default {
  encode,
  decode,
  canonicalEquals,
  canonicalEqual: canonicalEquals,
  canonicalize,
  encodeContainer,
  decodeContainer,
  encodeLGPK: encodeContainer,
  decodeLGPK: decodeContainer,
  LGValueError,
  LGPackContainerError,
};
