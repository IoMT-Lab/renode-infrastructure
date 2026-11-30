using Antmicro.Renode.Core;
using Antmicro.Renode.Peripherals.Bus;

namespace Antmicro.Renode.Peripherals
{
    // SPI controller driving the external Winbond-style flash; implements the command flow of SPI_SFLASH_TRANSMIT.
    public class DA16200_SPI : RegisterShim
    {
        public DA16200_SPI(IMachine machine) : base(machine, 0x1000)
        {
            systemBus = machine.GetSystemBus(this);
            IRQ = new GPIO();
            flash = new byte[FlashSize];
            ResetFlash();
        }

        public override void Reset()
        {
            base.Reset();
            ResetFlash();
            writeEnable = false;
        }

        public override uint ReadDoubleWord(long offset)
        {
            return Load(offset, 4);
        }

        public override void WriteDoubleWord(long offset, uint value)
        {
            switch(offset)
            {
            case ReqStart:
                Store(offset, value, 4);
                if(value != 0)
                {
                    Complete(value);
                }
                return;
            case ReqClrIrq:
                Store(IrqStatus, 0, 4);
                Store(IrqStatusDma, 0, 4);
                Store(IrqStatusSpi, 0, 4);
                Store(offset, value, 4);
                return;
            case ClkFreqS:
                var coreMhz = (Load(CoreFreq, 4) & 0x1FF) + 1;
                var requestedMhz = value & 0x1FF;
                var divider = requestedMhz > 0 && coreMhz > requestedMhz ? coreMhz / requestedMhz - 1 : 0;
                Store(offset, value, 4);
                Store(ClkFreqR, divider, 4);
                return;
            }
            Store(offset, value, 4);
        }

        public GPIO IRQ { get; }

        private void ResetFlash()
        {
            for(var i = 0; i < flash.Length; i++)
            {
                flash[i] = 0xFF;
            }
        }

        private void FillRead(byte command, uint address, byte[] buffer)
        {
            switch(command)
            {
            case 0x9F: // JEDEC ID
                if(buffer.Length > 0) buffer[0] = 0xEF;
                if(buffer.Length > 1) buffer[1] = 0x40;
                if(buffer.Length > 2) buffer[2] = 0x17;
                break;
            case 0x05:
                if(buffer.Length > 0) buffer[0] = (byte)(writeEnable ? 0x02 : 0x00);
                break;
            case 0x03:
                for(var i = 0; i < buffer.Length; i++)
                {
                    buffer[i] = flash[(address + i) % FlashSize];
                }
                break;
            }
        }

        private void Complete(uint request)
        {
            var command = (byte)Load(Cmd, 4);
            var address = Load(Addr, 4);
            var write = (Load(Rw, 4) & 1) != 0;
            var dmaAddress = Load(DmaTask0Addr, 4);
            var dma = (request & DmaAccOpEn) != 0;
            var length = dma ? (int)((Load(DmaTask0Ttl, 4) & 0xFFFFF) + 1) : (int)(Load(Ttl, 4) & 0xFFFFF);

            if(!write)
            {
                if(length > 0)
                {
                    var buffer = new byte[length];
                    FillRead(command, address, buffer);
                    if(dma)
                    {
                        systemBus.WriteBytes(buffer, dmaAddress);
                    }
                    else
                    {
                        var dout = 0u;
                        for(var i = 0; i < 4 && i < length; i++)
                        {
                            dout |= (uint)buffer[i] << (8 * i);
                        }
                        Store(AccDout, dout, 4);
                    }
                }
            }
            else if(command == 0x06)
            {
                writeEnable = true;
            }
            else if(command == 0x04)
            {
                writeEnable = false;
            }
            else if(command == 0x20 && writeEnable)
            {
                var start = address & ~0xFFFu;
                for(var i = 0u; i < 0x1000; i++)
                {
                    flash[(start + i) % FlashSize] = 0xFF;
                }
                writeEnable = false;
            }
            else if(command == 0x02 && writeEnable && length > 0)
            {
                if(dma)
                {
                    var buffer = systemBus.ReadBytes(dmaAddress, length);
                    for(var i = 0; i < length; i++)
                    {
                        flash[(address + i) % FlashSize] &= buffer[i];
                    }
                }
                writeEnable = false;
            }

            Store(IrqStatus, (request & (NonDmaOpEn | DmaAccOpEn | XipAccOpEn)) | TimeoutOpEn, 4);
            Store(IrqStatusDma, 1, 4);
            Store(IrqStatusSpi, 1, 4);
            IRQ.Set(true);
            IRQ.Set(false);
        }

        private readonly IBusController systemBus;
        private readonly byte[] flash;
        private bool writeEnable;

        private const int FlashSize = 8 * 1024 * 1024;

        private const long ReqStart = 0x004;
        private const long ReqClrIrq = 0x008;
        private const long IrqStatus = 0x010;
        private const long IrqStatusDma = 0x014;
        private const long IrqStatusSpi = 0x018;
        private const long CoreFreq = 0x024;
        private const long ClkFreqS = 0x100;
        private const long ClkFreqR = 0x104;
        private const long Rw = 0x140;
        private const long Cmd = 0x144;
        private const long Addr = 0x148;
        private const long Ttl = 0x150;
        private const long AccDout = 0x164;
        private const long DmaTask0Addr = 0x210;
        private const long DmaTask0Ttl = 0x214;

        private const uint TimeoutOpEn = 1u << 3;
        private const uint XipAccOpEn = 1u << 2;
        private const uint NonDmaOpEn = 1u << 1;
        private const uint DmaAccOpEn = 1u << 0;
    }
}
