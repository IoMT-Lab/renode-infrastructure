using Antmicro.Renode.Core;
using Antmicro.Renode.Logging;
using Antmicro.Renode.Peripherals.Bus;

namespace Antmicro.Renode.Peripherals
{
    // CRC32 accelerator used for image and retention-memory verification.
    public class HWCRC32 : IDoubleWordPeripheral, IKnownSize
    {
        public HWCRC32(IMachine machine)
        {
            systemBus = machine.GetSystemBus(this);
            Reset();
        }

        public void Reset()
        {
            req = 0;
            opEn = 0;
            typCtrl = 0;
            seed = 0xFFFFFFFF;
            addrMin = 0;
            addrMax = 0;
            pseudo = 0;
            calVal = seed ^ 0xFFFFFFFF;
            calSta = 0;
            calValRev = calVal;
        }

        public uint ReadDoubleWord(long offset)
        {
            switch(offset)
            {
            case 0x00: return req;
            case 0x04: return opEn;
            case 0x08: return typCtrl;
            case 0x0C: return seed;
            case 0x10: return addrMin;
            case 0x14: return addrMax;
            case 0x18: return pseudo;
            case 0x20: return calVal;
            case 0x24: return calSta;
            case 0x28: return calValRev;
            default: return 0;
            }
        }

        public void WriteDoubleWord(long offset, uint value)
        {
            switch(offset)
            {
            case 0x00:
                req = value;
                if((value & 0x1) != 0)
                {
                    calVal = seed ^ 0xFFFFFFFF;
                    calValRev = calVal;
                    calSta = 0;
                }
                if((value & 0x2) != 0)
                {
                    Start();
                }
                if((value & 0x4) != 0)
                {
                    calSta = 0;
                }
                break;
            case 0x04: opEn = value; break;
            case 0x08: typCtrl = value; break;
            case 0x0C:
                seed = value;
                calVal = value ^ 0xFFFFFFFF;
                calValRev = calVal;
                break;
            case 0x10: addrMin = value; break;
            case 0x14: addrMax = value; break;
            case 0x18:
                pseudo = value;
                calVal = Crc32Update(calVal, new[] { (byte)value, (byte)(value >> 8), (byte)(value >> 16), (byte)(value >> 24) });
                calValRev = calVal;
                break;
            }
        }

        public long Size => 0x100;

        private void Start()
        {
            if((opEn & 1) == 0)
            {
                return;
            }
            calSta = 0;
            calVal = addrMax <= addrMin ? seed : CrcOverMemory();
            calValRev = calVal;
            this.Log(LogLevel.Debug, "CRC start seed=0x{0:X8} range=[0x{1:X8},0x{2:X8}) value=0x{3:X8}", seed, addrMin, addrMax, calVal);
        }

        // The seed register holds the raw hardware seed, while the zlib-style CRC takes the "previous CRC" form
        private uint CrcOverMemory()
        {
            var crc = seed ^ 0xFFFFFFFF;
            var length = (int)(addrMax - addrMin);
            var data = systemBus.ReadBytes(addrMin, length);
            return Crc32Update(crc, data);
        }

        private static uint Crc32Update(uint crc, byte[] data)
        {
            crc = ~crc;
            foreach(var b in data)
            {
                crc = table[(crc ^ b) & 0xFF] ^ (crc >> 8);
            }
            return ~crc;
        }

        private static readonly uint[] table = BuildTable();

        private static uint[] BuildTable()
        {
            var result = new uint[256];
            for(uint i = 0; i < 256; i++)
            {
                var c = i;
                for(var k = 0; k < 8; k++)
                {
                    c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
                }
                result[i] = c;
            }
            return result;
        }

        private readonly IBusController systemBus;
        private uint req;
        private uint opEn;
        private uint typCtrl;
        private uint seed;
        private uint addrMin;
        private uint addrMax;
        private uint pseudo;
        private uint calVal;
        private uint calSta;
        private uint calValRev;
    }
}
