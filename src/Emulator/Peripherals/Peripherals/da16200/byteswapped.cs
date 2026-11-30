using Antmicro.Renode.Core;
using Antmicro.Renode.Peripherals.Bus;

namespace Antmicro.Renode.Peripherals
{
    // Window onto SRAM in which the bytes of every 32-bit word are reversed (used by the ntohl-style helpers).
    public class ByteSwappedWindow : IBytePeripheral, IWordPeripheral, IDoubleWordPeripheral, IKnownSize
    {
        public ByteSwappedWindow(IMachine machine, ulong target, long size)
        {
            systemBus = machine.GetSystemBus(this);
            this.target = target;
            Size = size;
        }

        public void Reset()
        {
        }

        public byte ReadByte(long offset)
        {
            return systemBus.ReadByte(target + Map(offset));
        }

        public void WriteByte(long offset, byte value)
        {
            systemBus.WriteByte(target + Map(offset), value);
        }

        public ushort ReadWord(long offset)
        {
            return (ushort)(ReadByte(offset) | (ReadByte(offset + 1) << 8));
        }

        public void WriteWord(long offset, ushort value)
        {
            WriteByte(offset, (byte)value);
            WriteByte(offset + 1, (byte)(value >> 8));
        }

        public uint ReadDoubleWord(long offset)
        {
            return (uint)(ReadWord(offset) | (ReadWord(offset + 2) << 16));
        }

        public void WriteDoubleWord(long offset, uint value)
        {
            WriteWord(offset, (ushort)value);
            WriteWord(offset + 2, (ushort)(value >> 16));
        }

        public long Size { get; }

        private static ulong Map(long offset)
        {
            return (ulong)((offset & ~3L) | (3 - (offset & 3)));
        }

        private readonly IBusController systemBus;
        private readonly ulong target;
    }
}
