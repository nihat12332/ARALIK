using System;
using System.Text;
using UnityEngine;

namespace Aralik
{
    public sealed class NetWriter
    {
        public byte[] data = new byte[512];
        public int length;

        public NetWriter Reset()
        {
            length = 0;
            return this;
        }

        void Room(int count)
        {
            if (length + count > data.Length)
            {
                Array.Resize(ref data, Mathf.Max(data.Length * 2, length + count));
            }
        }

        public NetWriter Byte(int value)
        {
            Room(1);
            data[length++] = (byte)value;
            return this;
        }

        public NetWriter Bool(bool value) => Byte(value ? 1 : 0);

        public NetWriter UShort(int value)
        {
            Room(2);
            data[length++] = (byte)value;
            data[length++] = (byte)(value >> 8);
            return this;
        }

        public NetWriter Int(int value)
        {
            Room(4);
            data[length++] = (byte)value;
            data[length++] = (byte)(value >> 8);
            data[length++] = (byte)(value >> 16);
            data[length++] = (byte)(value >> 24);
            return this;
        }

        public NetWriter UInt(uint value) => Int((int)value);

        public NetWriter ULong(ulong value) => Int((int)(uint)value).Int((int)(uint)(value >> 32));

        public NetWriter Float(float value) => Int(BitConverter.SingleToInt32Bits(value));

        public NetWriter Text(string value)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(value ?? "");
            int count = Mathf.Min(bytes.Length, 2000);
            UShort(count);
            Room(count);
            Buffer.BlockCopy(bytes, 0, data, length, count);
            length += count;
            return this;
        }

        /// <summary>Position in steps of 1/64 m, good for levels up to 1 km.</summary>
        public NetWriter Pos(Vector3 p) => UShort(Pack(p.x)).UShort(Pack(p.y)).UShort(Pack(p.z));

        static int Pack(float v) => (ushort)(short)Mathf.Clamp(Mathf.RoundToInt(v * 64f), short.MinValue, short.MaxValue);

        // The authority must apply the very same values a receiver decodes from Pos().
        public static Vector3 WirePosition(Vector3 value) => new Vector3(
            unchecked((short)Pack(value.x)) / 64f,
            unchecked((short)Pack(value.y)) / 64f,
            unchecked((short)Pack(value.z)) / 64f);

        public NetWriter Angle(float degrees) => UShort(Mathf.RoundToInt(Mathf.Repeat(degrees, 360f) * (65535f / 360f)));

        /// <summary>Value between -1 and 1 in one byte.</summary>
        public NetWriter Unit(float value) => Byte(Mathf.RoundToInt((Mathf.Clamp(value, -1f, 1f) * 0.5f + 0.5f) * 255f));

        public NetWriter Color(Color32 c) => Byte(c.r).Byte(c.g).Byte(c.b);

        public NetWriter Bytes(byte[] source, int start, int count)
        {
            Room(count);
            Buffer.BlockCopy(source, start, data, length, count);
            length += count;
            return this;
        }

        public byte[] ToArray()
        {
            var copy = new byte[length];
            Buffer.BlockCopy(data, 0, copy, 0, length);
            return copy;
        }
    }

    /// <summary>Reads what NetWriter wrote. Running past the end throws, which drops the message and not the session.</summary>
    public sealed class NetReader
    {
        byte[] data;
        int at;
        int end;

        public NetReader Set(byte[] source, int start, int count)
        {
            data = source;
            at = start;
            end = start + count;
            return this;
        }

        public int Left => end - at;
        public int Position => at;
        public byte[] Raw => data;

        void Need(int count)
        {
            if (at + count > end)
            {
                throw new IndexOutOfRangeException("message too short");
            }
        }

        public byte Byte()
        {
            Need(1);
            return data[at++];
        }

        public bool Bool() => Byte() != 0;

        public int UShort()
        {
            Need(2);
            int value = data[at] | (data[at + 1] << 8);
            at += 2;
            return value;
        }

        public int Int()
        {
            Need(4);
            int value = data[at] | (data[at + 1] << 8) | (data[at + 2] << 16) | (data[at + 3] << 24);
            at += 4;
            return value;
        }

        public uint UInt() => (uint)Int();

        public ulong ULong()
        {
            uint low = UInt();
            uint high = UInt();
            return low | ((ulong)high << 32);
        }

        public float Float() => BitConverter.Int32BitsToSingle(Int());

        public string Text()
        {
            int count = UShort();
            Need(count);
            string value = Encoding.UTF8.GetString(data, at, count);
            at += count;
            return value;
        }

        public Vector3 Pos() => new Vector3((short)UShort() / 64f, (short)UShort() / 64f, (short)UShort() / 64f);
        public float Angle() => UShort() * (360f / 65535f);
        public float Unit() => Byte() / 255f * 2f - 1f;
        public Color32 Color() => new Color32(Byte(), Byte(), Byte(), 255);

        public void Skip(int count)
        {
            Need(count);
            at += count;
        }
    }
}
