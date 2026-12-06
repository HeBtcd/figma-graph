using System;
using System.Collections.Generic;
using System.Text;

namespace FigmaGraph
{
    public enum PackValueKind
    {
        Null = 0,
        False = 1,
        True = 2,
        Double = 3,
        String = 4,
        Array = 5,
        Object = 6,
        Integer = 7
    }

    public sealed class PackFormatException : Exception
    {
        public int Position { get; private set; }

        public PackFormatException(string message) : base(message)
        {
            Position = -1;
        }

        public PackFormatException(string message, int position) : base(message)
        {
            Position = position;
        }

        public PackFormatException(string message, int position, Exception innerException) : base(message, innerException)
        {
            Position = position;
        }
    }

    public sealed class PackValue
    {
        public static readonly PackValue Null = new PackValue(PackValueKind.Null, 0, 0.0, null, null, null);
        public static readonly PackValue False = new PackValue(PackValueKind.False, 0, 0.0, null, null, null);
        public static readonly PackValue True = new PackValue(PackValueKind.True, 0, 0.0, null, null, null);

        private readonly int _integer;
        private readonly double _double;
        private readonly string _string;
        private readonly List<PackValue> _array;
        private readonly List<KeyValuePair<string, PackValue>> _object;

        public PackValueKind Kind { get; private set; }

        private PackValue(
            PackValueKind kind,
            int integer,
            double doubleValue,
            string stringValue,
            List<PackValue> array,
            List<KeyValuePair<string, PackValue>> objectPairs)
        {
            Kind = kind;
            _integer = integer;
            _double = doubleValue;
            _string = stringValue;
            _array = array;
            _object = objectPairs;
        }

        public static PackValue FromBool(bool value)
        {
            return value ? True : False;
        }

        public static PackValue FromInt(int value)
        {
            return new PackValue(PackValueKind.Integer, value, 0.0, null, null, null);
        }

        public static PackValue FromDouble(double value)
        {
            if (!PackCodec.IsFinite(value))
                throw new ArgumentException("LGV1 cannot represent NaN or infinity.", "value");
            return new PackValue(PackValueKind.Double, 0, value, null, null, null);
        }

        public static PackValue FromString(string value)
        {
            if (value == null)
                throw new ArgumentNullException("value");
            PackCodec.RequireValidUtf16(value, "string value");
            return new PackValue(PackValueKind.String, 0, 0.0, value, null, null);
        }

        public static PackValue Array(IEnumerable<PackValue> items)
        {
            if (items == null)
                throw new ArgumentNullException("items");
            List<PackValue> copy = new List<PackValue>();
            foreach (PackValue item in items)
            {
                if (item == null)
                    throw new ArgumentException("Arrays cannot contain null PackValue references.", "items");
                copy.Add(item);
            }
            return new PackValue(PackValueKind.Array, 0, 0.0, null, copy, null);
        }

        public static PackValue Array(params PackValue[] items)
        {
            return Array((IEnumerable<PackValue>)items);
        }

        public static KeyValuePair<string, PackValue> Pair(string key, PackValue value)
        {
            return new KeyValuePair<string, PackValue>(key, value);
        }

        public static PackValue Object(IEnumerable<KeyValuePair<string, PackValue>> pairs)
        {
            if (pairs == null)
                throw new ArgumentNullException("pairs");
            List<KeyValuePair<string, PackValue>> copy = new List<KeyValuePair<string, PackValue>>();
            HashSet<string> keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, PackValue> pair in pairs)
            {
                if (pair.Key == null)
                    throw new ArgumentException("Object keys cannot be null.", "pairs");
                if (pair.Value == null)
                    throw new ArgumentException("Object values cannot be null PackValue references.", "pairs");
                PackCodec.RequireValidUtf16(pair.Key, "object key");
                if (!keys.Add(pair.Key))
                    throw new ArgumentException("Duplicate object key: " + pair.Key, "pairs");
                copy.Add(pair);
            }
            return new PackValue(PackValueKind.Object, 0, 0.0, null, null, copy);
        }

        public static PackValue Object(params KeyValuePair<string, PackValue>[] pairs)
        {
            return Object((IEnumerable<KeyValuePair<string, PackValue>>)pairs);
        }

        internal static PackValue FromDecodedString(string value)
        {
            return new PackValue(PackValueKind.String, 0, 0.0, value, null, null);
        }

        internal static PackValue FromDecodedArray(List<PackValue> items)
        {
            return new PackValue(PackValueKind.Array, 0, 0.0, null, items, null);
        }

        internal static PackValue FromDecodedObject(List<KeyValuePair<string, PackValue>> pairs)
        {
            return new PackValue(PackValueKind.Object, 0, 0.0, null, null, pairs);
        }

        public bool AsBool()
        {
            if (Kind == PackValueKind.False) return false;
            if (Kind == PackValueKind.True) return true;
            throw InvalidKind("boolean");
        }

        public int AsInt()
        {
            if (Kind != PackValueKind.Integer)
                throw InvalidKind("integer");
            return _integer;
        }

        public double AsDouble()
        {
            if (Kind != PackValueKind.Double)
                throw InvalidKind("double");
            return _double;
        }

        public string AsString()
        {
            if (Kind != PackValueKind.String)
                throw InvalidKind("string");
            return _string;
        }

        public IReadOnlyList<PackValue> AsArray()
        {
            if (Kind != PackValueKind.Array)
                throw InvalidKind("array");
            return _array.AsReadOnly();
        }

        public IReadOnlyList<KeyValuePair<string, PackValue>> AsObject()
        {
            if (Kind != PackValueKind.Object)
                throw InvalidKind("object");
            return _object.AsReadOnly();
        }

        public PackValue Get(string key)
        {
            PackValue value;
            return TryGet(key, out value) ? value : null;
        }

        public bool TryGet(string key, out PackValue value)
        {
            if (key == null)
                throw new ArgumentNullException("key");
            if (Kind != PackValueKind.Object)
                throw InvalidKind("object");
            for (int i = 0; i < _object.Count; i++)
            {
                if (string.Equals(_object[i].Key, key, StringComparison.Ordinal))
                {
                    value = _object[i].Value;
                    return true;
                }
            }
            value = null;
            return false;
        }

        public byte[] Encode()
        {
            return PackCodec.Encode(this);
        }

        public static PackValue Decode(byte[] payload)
        {
            return PackCodec.Decode(payload);
        }

        private InvalidOperationException InvalidKind(string expected)
        {
            return new InvalidOperationException("PackValue kind is " + Kind + ", not " + expected + ".");
        }
    }

    public static class PackCodec
    {
        public const int MaxDepth = 128;

        private const byte TagNull = 0;
        private const byte TagFalse = 1;
        private const byte TagTrue = 2;
        private const byte TagDouble = 3;
        private const byte TagString = 4;
        private const byte TagArray = 5;
        private const byte TagObject = 6;
        private const byte TagInteger = 7;

        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);

        public static byte[] Encode(PackValue value)
        {
            if (value == null)
                throw new ArgumentNullException("value");

            Dictionary<string, int> stringIndexes = new Dictionary<string, int>(StringComparer.Ordinal);
            List<string> strings = new List<string>();
            Dictionary<PackValue, KeyValuePair<string, PackValue>[]> objectOrders = new Dictionary<PackValue, KeyValuePair<string, PackValue>[]>();
            HashSet<PackValue> recursionStack = new HashSet<PackValue>();
            CollectStrings(value, 0, stringIndexes, strings, objectOrders, recursionStack);

            ByteWriter writer = new ByteWriter(256);
            writer.WriteByte((byte)'L');
            writer.WriteByte((byte)'G');
            writer.WriteByte((byte)'V');
            writer.WriteByte((byte)'1');
            WriteUvarint(writer, (ulong)strings.Count);
            for (int i = 0; i < strings.Count; i++)
            {
                int byteCount = StrictUtf8.GetByteCount(strings[i]);
                WriteUvarint(writer, (ulong)byteCount);
                writer.WriteUtf8String(strings[i], byteCount);
            }
            WriteValue(writer, value, stringIndexes, objectOrders, 0);
            return writer.ToArray();
        }

        public static PackValue Decode(byte[] payload)
        {
            if (payload == null)
                throw new ArgumentNullException("payload");

            Reader reader = new Reader(payload);
            ExpectMagic(reader);
            ulong stringCount64 = ReadUvarint(reader, "string count");
            if (stringCount64 > int.MaxValue)
                throw Error("string count is too large", reader.Position);
            if (stringCount64 > (ulong)reader.Remaining)
                throw Error("truncated string table", reader.Position);

            int stringCount = (int)stringCount64;
            string[] strings = new string[stringCount];
            HashSet<string> seenStrings = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < stringCount; i++)
            {
                ulong length64 = ReadUvarint(reader, "string length");
                if (length64 > int.MaxValue)
                    throw Error("string length is too large", reader.Position);
                if (length64 > (ulong)reader.Remaining)
                    throw Error("truncated string data", reader.Position);
                int length = (int)length64;
                int stringPosition = reader.Position;
                string s;
                try
                {
                    s = reader.ReadUtf8String(length);
                }
                catch (DecoderFallbackException exception)
                {
                    throw new PackFormatException("invalid UTF-8 in string table", stringPosition, exception);
                }
                if (!seenStrings.Add(s))
                    throw Error("duplicate string table entry", stringPosition);
                strings[i] = s;
            }

            StringTableReader stringTable = new StringTableReader(strings);
            PackValue value = ReadValue(reader, stringTable, 0);
            if (stringTable.FirstUseCount != stringCount)
                throw Error("string table contains unused entries", reader.Position);
            if (reader.Remaining != 0)
                throw Error("trailing bytes after root value", reader.Position);
            return value;
        }

        public static bool TryDecode(byte[] payload, out PackValue value)
        {
            value = null;
            if (payload == null)
                return false;
            try
            {
                value = Decode(payload);
                return true;
            }
            catch (PackFormatException)
            {
                return false;
            }
        }

        internal static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        internal static void RequireValidUtf16(string value, string description)
        {
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (char.IsHighSurrogate(c))
                {
                    if (i + 1 >= value.Length || !char.IsLowSurrogate(value[i + 1]))
                        throw new ArgumentException("Invalid unpaired high surrogate in " + description + ".", "value");
                    i++;
                }
                else if (char.IsLowSurrogate(c))
                {
                    throw new ArgumentException("Invalid unpaired low surrogate in " + description + ".", "value");
                }
            }
        }

        private static void ExpectMagic(Reader reader)
        {
            if (reader.Remaining < 4)
                throw Error("truncated LGV1 magic", reader.Position);
            if (reader.ReadByte("magic") != (byte)'L' ||
                reader.ReadByte("magic") != (byte)'G' ||
                reader.ReadByte("magic") != (byte)'V' ||
                reader.ReadByte("magic") != (byte)'1')
                throw Error("bad LGV1 magic", 0);
        }

        private static PackFormatException Error(string message, int position)
        {
            return new PackFormatException(message, position);
        }

        private static void CollectStrings(
            PackValue value,
            int depth,
            Dictionary<string, int> stringIndexes,
            List<string> strings,
            Dictionary<PackValue, KeyValuePair<string, PackValue>[]> objectOrders,
            HashSet<PackValue> recursionStack)
        {
            if (value == null)
                throw new PackFormatException("invalid structure: null PackValue reference");
            if (depth > MaxDepth)
                throw new PackFormatException("value graph exceeds maximum depth of " + MaxDepth);
            if (!recursionStack.Add(value))
                throw new PackFormatException("value graph contains a cycle");

            try
            {
                switch (value.Kind)
                {
                    case PackValueKind.Null:
                    case PackValueKind.False:
                    case PackValueKind.True:
                    case PackValueKind.Integer:
                        break;
                    case PackValueKind.Double:
                        if (!IsFinite(value.AsDouble()))
                            throw new PackFormatException("LGV1 cannot encode NaN or infinity");
                        break;
                    case PackValueKind.String:
                        InternString(value.AsString(), stringIndexes, strings);
                        break;
                    case PackValueKind.Array:
                        IReadOnlyList<PackValue> array = value.AsArray();
                        for (int i = 0; i < array.Count; i++)
                            CollectStrings(array[i], depth + 1, stringIndexes, strings, objectOrders, recursionStack);
                        break;
                    case PackValueKind.Object:
                        KeyValuePair<string, PackValue>[] ordered = CanonicalPairs(value.AsObject());
                        objectOrders[value] = ordered;
                        for (int i = 0; i < ordered.Length; i++)
                        {
                            if (ordered[i].Key == null)
                                throw new PackFormatException("invalid structure: null object key");
                            if (i > 0 && string.CompareOrdinal(ordered[i - 1].Key, ordered[i].Key) == 0)
                                throw new PackFormatException("invalid structure: duplicate object key " + ordered[i].Key);
                            InternString(ordered[i].Key, stringIndexes, strings);
                            CollectStrings(ordered[i].Value, depth + 1, stringIndexes, strings, objectOrders, recursionStack);
                        }
                        break;
                    default:
                        throw new PackFormatException("invalid structure: unknown PackValueKind " + (int)value.Kind);
                }
            }
            finally
            {
                recursionStack.Remove(value);
            }
        }

        private static void InternString(string value, Dictionary<string, int> stringIndexes, List<string> strings)
        {
            RequireValidUtf16(value, "string");
            if (stringIndexes.ContainsKey(value))
                return;
            stringIndexes.Add(value, strings.Count);
            strings.Add(value);
        }

        private static KeyValuePair<string, PackValue>[] CanonicalPairs(IReadOnlyList<KeyValuePair<string, PackValue>> pairs)
        {
            KeyValuePair<string, PackValue>[] copy = new KeyValuePair<string, PackValue>[pairs.Count];
            for (int i = 0; i < pairs.Count; i++)
                copy[i] = pairs[i];
            Array.Sort(copy, delegate (KeyValuePair<string, PackValue> a, KeyValuePair<string, PackValue> b)
            {
                return string.CompareOrdinal(a.Key, b.Key);
            });
            return copy;
        }

        private static void WriteValue(
            ByteWriter writer,
            PackValue value,
            Dictionary<string, int> stringIndexes,
            Dictionary<PackValue, KeyValuePair<string, PackValue>[]> objectOrders,
            int depth)
        {
            if (depth > MaxDepth)
                throw new PackFormatException("value graph exceeds maximum depth of " + MaxDepth);

            switch (value.Kind)
            {
                case PackValueKind.Null:
                    writer.WriteByte(TagNull);
                    break;
                case PackValueKind.False:
                    writer.WriteByte(TagFalse);
                    break;
                case PackValueKind.True:
                    writer.WriteByte(TagTrue);
                    break;
                case PackValueKind.Double:
                    {
                        double d = value.AsDouble();
                        if (IsFinite(d) && d == Math.Truncate(d) && d >= int.MinValue && d <= int.MaxValue)
                        {
                            writer.WriteByte(TagInteger);
                            WriteUvarint(writer, ZigzagEncode((int)d));
                        }
                        else
                        {
                            writer.WriteByte(TagDouble);
                            WriteDoubleLittleEndian(writer, d);
                        }
                    }
                    break;
                case PackValueKind.String:
                    writer.WriteByte(TagString);
                    WriteUvarint(writer, (ulong)stringIndexes[value.AsString()]);
                    break;
                case PackValueKind.Array:
                    writer.WriteByte(TagArray);
                    IReadOnlyList<PackValue> array = value.AsArray();
                    WriteUvarint(writer, (ulong)array.Count);
                    for (int i = 0; i < array.Count; i++)
                        WriteValue(writer, array[i], stringIndexes, objectOrders, depth + 1);
                    break;
                case PackValueKind.Object:
                    writer.WriteByte(TagObject);
                    KeyValuePair<string, PackValue>[] ordered = objectOrders[value];
                    WriteUvarint(writer, (ulong)ordered.Length);
                    for (int i = 0; i < ordered.Length; i++)
                    {
                        WriteUvarint(writer, (ulong)stringIndexes[ordered[i].Key]);
                        WriteValue(writer, ordered[i].Value, stringIndexes, objectOrders, depth + 1);
                    }
                    break;
                case PackValueKind.Integer:
                    writer.WriteByte(TagInteger);
                    WriteUvarint(writer, ZigzagEncode(value.AsInt()));
                    break;
                default:
                    throw new PackFormatException("invalid structure: unknown PackValueKind " + (int)value.Kind);
            }
        }

        private static PackValue ReadValue(Reader reader, StringTableReader stringTable, int depth)
        {
            if (depth > MaxDepth)
                throw Error("value graph exceeds maximum depth of " + MaxDepth, reader.Position);

            int tagPosition = reader.Position;
            byte tag = reader.ReadByte("value tag");
            switch (tag)
            {
                case TagNull:
                    return PackValue.Null;
                case TagFalse:
                    return PackValue.False;
                case TagTrue:
                    return PackValue.True;
                case TagDouble:
                    {
                        double value = reader.ReadDoubleLittleEndian();
                        if (!IsFinite(value))
                            throw Error("non-finite double in LGV1 payload", tagPosition);
                        return PackValue.FromDouble(value);
                    }
                case TagString:
                    return PackValue.FromDecodedString(stringTable.Use(reader));
                case TagArray:
                    {
                        ulong count64 = ReadUvarint(reader, "array length");
                        if (count64 > int.MaxValue)
                            throw Error("array length is too large", reader.Position);
                        if (count64 > (ulong)reader.Remaining)
                            throw Error("truncated array", reader.Position);
                        int count = (int)count64;
                        List<PackValue> items = new List<PackValue>(count);
                        for (int i = 0; i < count; i++)
                            items.Add(ReadValue(reader, stringTable, depth + 1));
                        return PackValue.FromDecodedArray(items);
                    }
                case TagObject:
                    {
                        ulong count64 = ReadUvarint(reader, "object pair count");
                        if (count64 > int.MaxValue)
                            throw Error("object pair count is too large", reader.Position);
                        if (count64 > (ulong)(reader.Remaining / 2))
                            throw Error("truncated object", reader.Position);
                        int count = (int)count64;
                        List<KeyValuePair<string, PackValue>> pairs = new List<KeyValuePair<string, PackValue>>(count);
                        string previousKey = null;
                        for (int i = 0; i < count; i++)
                        {
                            int keyPosition = reader.Position;
                            string key = stringTable.Use(reader);
                            if (previousKey != null && string.CompareOrdinal(key, previousKey) <= 0)
                                throw Error("object keys are duplicate or not in canonical sorted order: " + key, keyPosition);
                            previousKey = key;
                            PackValue child = ReadValue(reader, stringTable, depth + 1);
                            pairs.Add(new KeyValuePair<string, PackValue>(key, child));
                        }
                        return PackValue.FromDecodedObject(pairs);
                    }
                case TagInteger:
                    {
                        ulong raw = ReadUvarint(reader, "integer");
                        long magnitude = (long)(raw >> 1);
                        long value = (raw & 1UL) == 0UL ? magnitude : -magnitude - 1L;
                        if (value < int.MinValue || value > int.MaxValue)
                            throw Error("integer is outside the signed 32-bit range", tagPosition);
                        return PackValue.FromInt((int)value);
                    }
                default:
                    throw Error("unknown LGV1 value tag " + tag, tagPosition);
            }
        }

        private sealed class StringTableReader
        {
            private readonly string[] _strings;
            private readonly bool[] _used;
            public int FirstUseCount;

            public StringTableReader(string[] strings)
            {
                _strings = strings;
                _used = new bool[strings.Length];
            }

            public string Use(Reader reader)
            {
                int position = reader.Position;
                ulong index64 = ReadUvarint(reader, "string table index");
                if (index64 >= (ulong)_strings.Length)
                    throw Error("bad string table index " + index64, position);
                int index = (int)index64;
                if (!_used[index])
                {
                    if (index != FirstUseCount)
                        throw Error("string table entries are not in first-use order", position);
                    _used[index] = true;
                    FirstUseCount++;
                }
                return _strings[index];
            }
        }

        private static ulong ZigzagEncode(int value)
        {
            uint encoded = ((uint)value << 1) ^ (uint)(value >> 31);
            return encoded;
        }

        private static void WriteUvarint(ByteWriter writer, ulong value)
        {
            while (value >= 0x80UL)
            {
                writer.WriteByte((byte)((value & 0x7fUL) | 0x80UL));
                value >>= 7;
            }
            writer.WriteByte((byte)value);
        }

        private static ulong ReadUvarint(Reader reader, string description)
        {
            int start = reader.Position;
            ulong result = 0;
            for (int i = 0; i < 10; i++)
            {
                byte b = reader.ReadByte(description);
                if (i == 9 && ((b & 0x80) != 0 || (b & 0x7f) > 1))
                    throw Error("malformed varint for " + description + " (exceeds 64 bits)", start);

                result |= (ulong)(b & 0x7f) << (i * 7);
                if ((b & 0x80) == 0)
                {
                    if (i > 0 && b == 0)
                        throw Error("malformed varint for " + description + " (non-minimal encoding)", start);
                    return result;
                }
            }
            throw Error("malformed varint for " + description, start);
        }

        private static void WriteDoubleLittleEndian(ByteWriter writer, double value)
        {
            byte[] bytes = BitConverter.GetBytes(value);
            if (!BitConverter.IsLittleEndian)
                Array.Reverse(bytes);
            writer.WriteBytes(bytes);
        }

        private sealed class ByteWriter
        {
            private byte[] _buffer;
            private int _count;

            public ByteWriter(int capacity)
            {
                _buffer = new byte[Math.Max(16, capacity)];
                _count = 0;
            }

            public void WriteByte(byte value)
            {
                Ensure(1);
                _buffer[_count++] = value;
            }

            public void WriteBytes(byte[] bytes)
            {
                Ensure(bytes.Length);
                Buffer.BlockCopy(bytes, 0, _buffer, _count, bytes.Length);
                _count += bytes.Length;
            }

            public void WriteUtf8String(string value, int byteCount)
            {
                Ensure(byteCount);
                int written = StrictUtf8.GetBytes(value, 0, value.Length, _buffer, _count);
                _count += written;
            }

            public byte[] ToArray()
            {
                byte[] result = new byte[_count];
                Buffer.BlockCopy(_buffer, 0, result, 0, _count);
                return result;
            }

            private void Ensure(int count)
            {
                if (_count + count <= _buffer.Length)
                    return;
                int capacity = _buffer.Length;
                while (capacity < _count + count)
                    capacity = capacity * 2;
                byte[] next = new byte[capacity];
                Buffer.BlockCopy(_buffer, 0, next, 0, _count);
                _buffer = next;
            }
        }

        private sealed class Reader
        {
            private readonly byte[] _buffer;

            public int Position { get; private set; }

            public int Remaining
            {
                get { return _buffer.Length - Position; }
            }

            public Reader(byte[] buffer)
            {
                _buffer = buffer;
                Position = 0;
            }

            public byte ReadByte(string description)
            {
                if (Position >= _buffer.Length)
                    throw Error("truncated " + description, Position);
                byte value = _buffer[Position];
                Position++;
                return value;
            }

            public string ReadUtf8String(int count)
            {
                if (count < 0 || count > Remaining)
                    throw Error("truncated string data", Position);
                string result = StrictUtf8.GetString(_buffer, Position, count);
                Position += count;
                return result;
            }

            public double ReadDoubleLittleEndian()
            {
                if (Remaining < 8)
                    throw Error("truncated float64", Position);
                double value;
                if (BitConverter.IsLittleEndian)
                {
                    value = BitConverter.ToDouble(_buffer, Position);
                }
                else
                {
                    byte[] reversed = new byte[8];
                    for (int i = 0; i < 8; i++)
                        reversed[i] = _buffer[Position + 7 - i];
                    value = BitConverter.ToDouble(reversed, 0);
                }
                Position += 8;
                return value;
            }
        }
    }
}
