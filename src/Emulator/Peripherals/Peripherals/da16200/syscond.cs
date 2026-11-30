using Antmicro.Renode.Core;

namespace Antmicro.Renode.Peripherals
{
    // Cache controller status shim at 0x500D0000: the status word at 0x4 follows the last command written to 0x0.
    public class SysConD : RegisterShim
    {
        public SysConD(IMachine machine) : base(machine, 0x1000)
        {
        }

        public override byte ReadByte(long offset)
        {
            RefreshStatus();
            return base.ReadByte(offset);
        }

        public override ushort ReadWord(long offset)
        {
            RefreshStatus();
            return base.ReadWord(offset);
        }

        public override uint ReadDoubleWord(long offset)
        {
            RefreshStatus();
            return base.ReadDoubleWord(offset);
        }

        public override void WriteDoubleWord(long offset, uint value)
        {
            base.WriteDoubleWord(offset, value);
            if(offset != 0)
            {
                return;
            }

            var status = Load(4, 4);
            if((value & 0x18) == 0x18)
            {
                status = 0;
            }
            else if((value & 0x01) != 0)
            {
                status = ((status | 0x10) & ~0x3u) | 0x2;
            }
            else if((value & 0x08) != 0)
            {
                status |= 0x10;
            }
            Store(4, status, 4);
        }

        private void RefreshStatus()
        {
            var command = Load(0, 4);
            if((command & 0x18) == 0x18)
            {
                Store(4, 0x00, 4);
            }
            else if((command & 0x01) != 0)
            {
                Store(4, 0x12, 4);
            }
            else if((command & 0x08) != 0)
            {
                Store(4, 0x10, 4);
            }
        }
    }
}
