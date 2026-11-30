using Antmicro.Renode.Core;

namespace Antmicro.Renode.Peripherals
{
    // CryptoCell-312 shim: reports the identity/config words checked by CC_LibInit, keeps the interrupt and
    // RNG status asserted, and returns changing non-zero entropy words.
    public class DA16200_ACrypt : RegisterShim
    {
        public DA16200_ACrypt(IMachine machine) : base(machine, 0x2000)
        {
            ApplyDefaults();
        }

        public override void Reset()
        {
            base.Reset();
            ApplyDefaults();
        }

        public override uint ReadDoubleWord(long offset)
        {

            if(offset == HostIrr)
            {
                // RNG (0x400) and data-path completion (0x800) interrupts stay asserted
                return 0xC00;
            }
            if(offset == RngIsr)
            {
                return 1;
            }
            if(offset >= EhrData0 && offset <= EhrLast)
            {
                lfsr ^= lfsr << 13;
                lfsr ^= lfsr >> 17;
                lfsr ^= lfsr << 5;
                if(lfsr == 0)
                {
                    lfsr = 0x6D2B79F5;
                }
                return lfsr;
            }
            return base.ReadDoubleWord(offset);
        }

        private void ApplyDefaults()
        {
            lfsr = 0x12345678;
            Store(0xB0, 0x1, 4);
            Store(0xB4, 0x1, 4);
            Store(0xFE0, 0xC0, 4);
            Store(0xFE4, 0xB0, 4);
            Store(0xFE8, 0x0B, 4);
            Store(0xFEC, 0x00, 4);
            Store(0xFD0, 0x04, 4);
            Store(0xFF0, 0x0D, 4);
            Store(0xFF4, 0xF0, 4);
            Store(0xFF8, 0x05, 4);
            Store(0xFFC, 0xB1, 4);
            Store(NvmIsIdle, 0x1, 4);
            Store(LcsValue, 0x0, 4);
            Store(OtpAddrWidth, 0x6, 4);
            Store(DcuEn0, 0xC0000000, 4);
        }

        private uint lfsr;

        private const long HostIrr = 0x0A00;
        private const long RngIsr = 0x0104;
        private const long EhrData0 = 0x0114;
        private const long EhrLast = 0x0128;
        private const long DcuEn0 = 0x1E00;
        private const long NvmIsIdle = 0x1F10;
        private const long LcsValue = 0x1F14;
        private const long OtpAddrWidth = 0x1F2C;
    }
}
