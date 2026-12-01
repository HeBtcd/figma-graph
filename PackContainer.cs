using System;
using System.Collections.Generic;

namespace LiveGraph
{
    /// <summary>Thrown when an LGPK container is malformed or cannot be written canonically.</summary>
    public sealed class PackContainerException : Exception
    {
        public int Position { get; private set; }

        public PackContainerException(string message) : base(message)
        {
            Position = -1;
        }

        public PackContainerException(string message, int position) : base(message)
        {
            Position = position;
        }
    }

    /// <summary>
    /// One LGPK section. The payload array is retained rather than copied; callers should treat it as immutable.
    /// </summary>
    public sealed class PackContainerSection
    {
        public string Id { get; private set; }
        public byte[] Payload { get; private set; }

        public PackContainerSection(string id, byte[] payload)
        {
            PackContainer.ValidateSectionId(id);
            if (payload == null)
                throw new ArgumentNullException("payload");
            Id = id;
            Payload = payload;
        }
    }

    /// <summary>
    /// Structured representation of an LGPK version-1 container.
    ///
    /// Sections are canonicalized in ordinal ID order. The container is a generic transport;
    /// section meaning and artifact policy belong to the producer, not this type.
    /// </summary>
    public sealed class PackContainer
    {
        public const int Version = 1;
        public const int MaxSectionCount = 65535;

        private readonly List<PackContainerSection> _sections;

        public IReadOnlyList<PackContainerSection> Sections
        {
            get { return _sections; }
        }

        public int Count
        {
            get { return _sections.Count; }
        }

        public PackContainer(IEnumerable<PackContainerSection> sections)
        {
            if (sections == null)
                throw new ArgumentNullException("sections");
            _sections = new List<PackContainerSection>();
            foreach (PackContainerSection section in sections)
            {
                if (section == null)
                    throw new ArgumentException("Container section list cannot contain null entries.", "sections");
                _sections.Add(section);
            }
            if (_sections.Count > MaxSectionCount)
                throw new ArgumentException("LGPK cannot contain more than " + MaxSectionCount + " sections.", "sections");

            _sections.Sort(delegate (PackContainerSection a, PackContainerSection b)
            {
                return string.CompareOrdinal(a.Id, b.Id);
            });
            for (int i = 1; i < _sections.Count; i++)
            {
                if (string.CompareOrdinal(_sections[i - 1].Id, _sections[i].Id) == 0)
                    throw new ArgumentException("Duplicate LGPK section id: " + _sections[i].Id, "sections");
            }
        }

        public bool TryGetSection(string id, out byte[] payload)
        {
            ValidateSectionId(id);
            for (int i = 0; i < _sections.Count; i++)
            {
                if (string.Equals(_sections[i].Id, id, StringComparison.Ordinal))
                {
                    payload = _sections[i].Payload;
                    return true;
                }
            }
            payload = null;
            return false;
        }

        /// <summary>Returns the payload for a section, or null when the section is absent.</summary>
        public byte[] GetSection(string id)
        {
            byte[] payload;
            return TryGetSection(id, out payload) ? payload : null;
        }

        public byte[] Encode()
        {
            long totalLength = 7;
            for (int i = 0; i < _sections.Count; i++)
            {
                totalLength += 8L + _sections[i].Payload.Length;
                if (totalLength > int.MaxValue)
                    throw new PackContainerException("LGPK container is too large to encode as one byte array");
            }

            byte[] output = new byte[(int)totalLength];
            int position = 0;
            output[position++] = (byte)'L';
            output[position++] = (byte)'G';
            output[position++] = (byte)'P';
            output[position++] = (byte)'K';
            output[position++] = (byte)Version;
            output[position++] = (byte)(_sections.Count & 0xff);
            output[position++] = (byte)((_sections.Count >> 8) & 0xff);

            for (int i = 0; i < _sections.Count; i++)
            {
                PackContainerSection section = _sections[i];
                for (int c = 0; c < 4; c++)
                    output[position++] = (byte)section.Id[c];

                uint length = (uint)section.Payload.Length;
                output[position++] = (byte)(length & 0xff);
                output[position++] = (byte)((length >> 8) & 0xff);
                output[position++] = (byte)((length >> 16) & 0xff);
                output[position++] = (byte)((length >> 24) & 0xff);
                Buffer.BlockCopy(section.Payload, 0, output, position, section.Payload.Length);
                position += section.Payload.Length;
            }
            return output;
        }

        public static byte[] Encode(IEnumerable<PackContainerSection> sections)
        {
            return new PackContainer(sections).Encode();
        }

        public static PackContainer Read(byte[] data)
        {
            if (data == null)
                throw new ArgumentNullException("data");

            Reader reader = new Reader(data);
            if (reader.Remaining < 4)
                throw Error("truncated LGPK magic", reader.Position);
            if (reader.ReadByte() != (byte)'L' ||
                reader.ReadByte() != (byte)'G' ||
                reader.ReadByte() != (byte)'P' ||
                reader.ReadByte() != (byte)'K')
                throw Error("bad LGPK magic", 0);

            if (reader.Remaining < 3)
                throw Error("truncated LGPK header", reader.Position);
            int version = reader.ReadByte();
            if (version != Version)
                throw Error("unsupported LGPK version " + version, 4);

            int count = reader.ReadByte() | (reader.ReadByte() << 8);
            List<PackContainerSection> sections = new List<PackContainerSection>(count);
            string previousId = null;
            for (int i = 0; i < count; i++)
            {
                int sectionPosition = reader.Position;
                if (reader.Remaining < 8)
                    throw Error("truncated LGPK section header", sectionPosition);

                byte b0 = reader.ReadByte();
                byte b1 = reader.ReadByte();
                byte b2 = reader.ReadByte();
                byte b3 = reader.ReadByte();
                if (b0 > 0x7f || b1 > 0x7f || b2 > 0x7f || b3 > 0x7f)
                    throw Error("LGPK section id is not ASCII", sectionPosition);
                string id = new string(new char[] { (char)b0, (char)b1, (char)b2, (char)b3 });

                if (previousId != null)
                {
                    int order = string.CompareOrdinal(previousId, id);
                    if (order == 0)
                        throw Error("duplicate LGPK section id: " + id, sectionPosition);
                    if (order > 0)
                        throw Error("LGPK sections are out of canonical order", sectionPosition);
                }
                previousId = id;

                uint length = (uint)reader.ReadByte() |
                              ((uint)reader.ReadByte() << 8) |
                              ((uint)reader.ReadByte() << 16) |
                              ((uint)reader.ReadByte() << 24);
                if ((ulong)length > (ulong)reader.Remaining)
                    throw Error("truncated LGPK section payload", reader.Position);

                byte[] payload = reader.ReadBytes((int)length);
                sections.Add(new PackContainerSection(id, payload));
            }

            if (reader.Remaining != 0)
                throw Error("trailing bytes after LGPK sections", reader.Position);
            return new PackContainer(sections);
        }

        public static bool TryRead(byte[] data, out PackContainer container)
        {
            container = null;
            if (data == null)
                return false;
            try
            {
                container = Read(data);
                return true;
            }
            catch (PackContainerException)
            {
                return false;
            }
        }

        internal static void ValidateSectionId(string id)
        {
            if (id == null)
                throw new ArgumentNullException("id");
            if (id.Length != 4)
                throw new ArgumentException("LGPK section ids must contain exactly four ASCII characters.", "id");
            for (int i = 0; i < 4; i++)
            {
                if (id[i] > 0x7f)
                    throw new ArgumentException("LGPK section ids must contain only ASCII characters.", "id");
            }
        }

        private static PackContainerException Error(string message, int position)
        {
            return new PackContainerException(message, position);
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

            public byte ReadByte()
            {
                if (Position >= _buffer.Length)
                    throw Error("truncated LGPK data", Position);
                byte value = _buffer[Position];
                Position++;
                return value;
            }

            public byte[] ReadBytes(int count)
            {
                if (count < 0 || count > Remaining)
                    throw Error("truncated LGPK data", Position);
                byte[] result = new byte[count];
                Buffer.BlockCopy(_buffer, Position, result, 0, count);
                Position += count;
                return result;
            }
        }
    }
}
