using Antmicro.Renode.Core;

namespace Antmicro.Renode.Peripherals
{
    // Minimal WLAN MAC/PHY window: register storage plus the status registers the firmware busy-waits on.
    public class DA16200_WlanMac : RegisterShim
    {
        public DA16200_WlanMac(IMachine machine, long size = 0x100000) : base(machine, size)
        {
        }

        public override void Reset()
        {
            base.Reset();
            status = 0;
            monoCounter = 0;
        }

        public override uint ReadDoubleWord(long offset)
        {
            switch(offset)
            {
            case Status103390:
            case Status003390:
                if(status == 0)
                {
                    status = ReadyBit;
                }
                return status;
            case SoftReset:
                return 0;
            case MonoCounterLo:
                return monoCounter++;
            case TxCalDone:
                return 0x80000000;
            default:
                return base.ReadDoubleWord(offset);
            }
        }

        public override void WriteDoubleWord(long offset, uint value)
        {
            if(offset == Status103390 || offset == Status003390)
            {
                status = value | ReadyBit;
                return;
            }
            base.WriteDoubleWord(offset, value);
        }

        private uint status;
        private uint monoCounter;

        private const long Status103390 = 0x103390;
        private const long Status003390 = 0x003390;
        private const long SoftReset = 0x008050;
        private const long MonoCounterLo = 0x000120;
        private const long TxCalDone = 0x00F058;
        private const uint ReadyBit = 1u << 20;
    }
}
