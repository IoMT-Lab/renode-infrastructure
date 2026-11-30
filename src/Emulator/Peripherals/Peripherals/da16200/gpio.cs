using Antmicro.Renode.Core;
using Antmicro.Renode.Peripherals.Bus;

namespace Antmicro.Renode.Peripherals
{
    // Register-storage GPIO block whose input pins read as 'datain' (pin 3 high so the factory-reset key reads as released).
    [AllowedTranslations(AllowedTranslation.ByteToDoubleWord | AllowedTranslation.WordToDoubleWord)]
    public class DA16200_GPIO : IDoubleWordPeripheral, IKnownSize
    {
        public DA16200_GPIO(IMachine machine, ushort inputs = 0x0008)
        {
            this.inputs = inputs;
        }

        public void Reset()
        {
            System.Array.Clear(registers, 0, registers.Length);
            outputs = 0;
        }

        public uint ReadDoubleWord(long offset)
        {
            if(offset >= LowMaskedBase && offset < LowMaskedBase + 0x400)
            {
                return (uint)(inputs & ((offset - LowMaskedBase) >> 2) & 0xFF);
            }
            if(offset >= HighMaskedBase && offset < HighMaskedBase + 0x400)
            {
                return (uint)((inputs >> 8) & ((offset - HighMaskedBase) >> 2) & 0xFF);
            }
            switch(offset)
            {
            case DataOffset:
            case ExtPortAOffset:
            case ExtPortBOffset:
                return inputs;
            case DataOutOffset:
                return outputs;
            default:
                return registers[(offset >> 2) & (registers.Length - 1)];
            }
        }

        public void WriteDoubleWord(long offset, uint value)
        {
            if(offset >= LowMaskedBase && offset < LowMaskedBase + 0x400)
            {
                var mask = (uint)(((offset - LowMaskedBase) >> 2) & 0xFF);
                outputs = (ushort)((outputs & ~mask) | (value & mask));
                return;
            }
            if(offset >= HighMaskedBase && offset < HighMaskedBase + 0x400)
            {
                var mask = (uint)(((offset - HighMaskedBase) >> 2) & 0xFF);
                outputs = (ushort)((outputs & ~(mask << 8)) | ((value & mask) << 8));
                return;
            }
            if(offset == DataOutOffset)
            {
                outputs = (ushort)value;
            }
            registers[(offset >> 2) & (registers.Length - 1)] = value;
        }

        public long Size => 0x1000;

        private readonly ushort inputs;
        private ushort outputs;
        private readonly uint[] registers = new uint[0x1000 / 4];

        private const long DataOffset = 0x000;
        private const long DataOutOffset = 0x004;
        private const long ExtPortAOffset = 0x028;
        private const long ExtPortBOffset = 0x030;
        private const long LowMaskedBase = 0x400;
        private const long HighMaskedBase = 0x800;
    }
}
