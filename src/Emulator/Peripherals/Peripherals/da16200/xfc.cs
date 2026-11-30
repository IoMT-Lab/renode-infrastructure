using System;
using System.IO;

using Antmicro.Renode.Core;
using Antmicro.Renode.Logging;
using Antmicro.Renode.Peripherals.Bus;

namespace Antmicro.Renode.Peripherals
{
    // QSPI flash controller with a 4 MiB serial flash behind it, covering the register-driven read/program/erase
    // flow used by the SDK flash driver (SPI command mode, with or without DMA).
    public class XFC : IDoubleWordPeripheral, IKnownSize
    {
        public XFC(IMachine machine, string backingFile = null, bool persist = false)
        {
            systemBus = machine.GetSystemBus(this);
            IRQ = new GPIO();
            this.persist = persist;
            this.backingFile = backingFile;
            flash = new byte[FlashSize];
            LoadBackingFile();
            Reset();
        }

        public void Reset()
        {
            Array.Clear(registers, 0, registers.Length);
            status1 = 0;
            writeEnable = false;
            IRQ.Unset();
        }

        public uint ReadDoubleWord(long offset)
        {
            return registers[RegisterIndex(offset)];
        }

        public void WriteDoubleWord(long offset, uint value)
        {
            switch(offset)
            {
            case RegOpEn:
            case RegReqClrIrq:
                registers[RegisterIndex(offset)] = value;
                break;
            case RegReqStart:
                registers[RegisterIndex(offset)] = value;
                registers[RegisterIndex(RegIrqStatus)] = value | TimeoutOpEn;
                HandleRequest(value);
                SetDone(value);
                IRQ.Set();
                IRQ.Unset();
                break;
            case RegReqClrOp:
                registers[RegisterIndex(offset)] = value;
                registers[RegisterIndex(RegIrqStatus)] &= ~value;
                break;
            default:
                registers[RegisterIndex(offset)] = value;
                break;
            }
        }

        public GPIO IRQ { get; }

        public long Size => 0x1000;

        private static int RegisterIndex(long offset)
        {
            return (int)((offset >> 2) & (RegisterCount - 1));
        }

        private void LoadBackingFile()
        {
            for(var i = 0; i < flash.Length; i++)
            {
                flash[i] = 0xFF;
            }
            if(string.IsNullOrEmpty(backingFile))
            {
                return;
            }
            if(!File.Exists(backingFile))
            {
                this.Log(LogLevel.Warning, "Flash backing file '{0}' not found, starting with an erased flash", backingFile);
                return;
            }
            var content = File.ReadAllBytes(backingFile);
            Array.Copy(content, flash, Math.Min(content.Length, flash.Length));
        }

        private void Persist(uint address, uint length)
        {
            if(!persist || string.IsNullOrEmpty(backingFile))
            {
                return;
            }
            using(var stream = new FileStream(backingFile, FileMode.OpenOrCreate, FileAccess.Write))
            {
                stream.SetLength(Math.Max(stream.Length, flash.Length));
                for(uint done = 0; done < length;)
                {
                    var position = (address + done) % (uint)flash.Length;
                    var chunk = (int)Math.Min(length - done, (uint)flash.Length - position);
                    stream.Seek(position, SeekOrigin.Begin);
                    stream.Write(flash, (int)position, chunk);
                    done += (uint)chunk;
                }
            }
        }

        private void FlashWrite(uint address, byte[] source, int length)
        {
            for(var i = 0; i < length; i++)
            {
                flash[(address + i) % flash.Length] = source[i];
            }
            Persist(address, (uint)length);
        }

        private void FlashErase(uint address, uint length)
        {
            for(uint i = 0; i < length; i++)
            {
                flash[(address + i) % flash.Length] = 0xFF;
            }
            Persist(address, length);
        }

        private void FillReadData(uint command, uint address, byte[] buffer, int length)
        {
            switch(command & 0xFF)
            {
            case 0x9F: // RDID
                FillWith(buffer, length, 0xFF);
                buffer[0] = 0xEF;
                if(length > 1) buffer[1] = 0x60;
                if(length > 2) buffer[2] = 0x16;
                break;
            case 0x90: // REMS
                FillWith(buffer, length, 0xFF);
                buffer[0] = 0x00;
                if(length > 1) buffer[1] = 0x15;
                break;
            case 0x05: // RDSR1
                FillWith(buffer, length, 0xFF);
                buffer[0] = status1;
                break;
            case 0x35: // RDSR2
            case 0x15: // RDSR3
                FillWith(buffer, length, 0x00);
                break;
            case 0x5A: // RSFDP
                for(var i = 0; i < length; i++)
                {
                    var offset = address + i;
                    buffer[i] = offset < SfdpStub.Length ? SfdpStub[offset] : (byte)0xFF;
                }
                break;
            default: // READ, FAST READ and anything else
                for(var i = 0; i < length; i++)
                {
                    buffer[i] = flash[(address + i) % flash.Length];
                }
                break;
            }
        }

        private static void FillWith(byte[] buffer, int length, byte value)
        {
            for(var i = 0; i < length; i++)
            {
                buffer[i] = value;
            }
        }

        private void ClearWriteEnable()
        {
            writeEnable = false;
            status1 &= unchecked((byte)~WriteEnableLatch);
        }

        private void HandleRequest(uint operationMask)
        {
            var command = registers[RegisterIndex(SpiCmd)];
            var address = registers[RegisterIndex(SpiAddr)];
            var rw = registers[RegisterIndex(SpiRw)];
            var length = (int)(registers[RegisterIndex(SpiTtl)] & 0xFFFFF);
            var dma = (operationMask & 1) != 0;

            switch(command & 0xFF)
            {
            case 0x06: // WREN
            case 0x50: // WRENA
                writeEnable = true;
                status1 |= WriteEnableLatch;
                break;
            case 0x04: // WRDI
                ClearWriteEnable();
                break;
            case 0x20: // 4 KiB sector erase
            case 0x21:
                if(writeEnable) FlashErase(address, 4 * 1024);
                ClearWriteEnable();
                break;
            case 0x52: // 32 KiB block erase
                if(writeEnable) FlashErase(address, 32 * 1024);
                ClearWriteEnable();
                break;
            case 0xD8: // 64 KiB block erase
                if(writeEnable) FlashErase(address, 64 * 1024);
                ClearWriteEnable();
                break;
            case 0x60: // chip erase
                if(writeEnable) FlashErase(0, (uint)flash.Length);
                ClearWriteEnable();
                break;
            case 0x01: // write status registers
            case 0x31:
            case 0x11:
                ClearWriteEnable();
                break;
            }

            if(rw == SpiRead)
            {
                if(dma)
                {
                    var buffer = new byte[length];
                    FillReadData(command, address, buffer, length);
                    systemBus.WriteBytes(buffer, registers[RegisterIndex(DmaTask0Addr)]);
                }
                else
                {
                    var buffer = new byte[4];
                    FillReadData(command, address, buffer, Math.Min(length, 4));
                    registers[RegisterIndex(SpiAccDout)] = BitConverter.ToUInt32(buffer, 0);
                }
                return;
            }

            if(rw == SpiWrite && writeEnable && length > 0)
            {
                if(dma)
                {
                    var buffer = systemBus.ReadBytes(registers[RegisterIndex(DmaTask0Addr)], length);
                    FlashWrite(address, buffer, length);
                }
                else
                {
                    var buffer = BitConverter.GetBytes(registers[RegisterIndex(SpiAccDin)]);
                    FlashWrite(address, buffer, Math.Min(length, 4));
                }
                ClearWriteEnable();
            }
        }

        private void SetDone(uint operationMask)
        {
            if((operationMask & 2) != 0)
            {
                registers[RegisterIndex(IrqStatusSpi)] = AccDone;
            }
            if((operationMask & 1) != 0)
            {
                registers[RegisterIndex(IrqStatusDma)] = AccDone;
            }
            if((operationMask & 4) != 0)
            {
                registers[RegisterIndex(IrqStatusXip)] = AccDone;
            }
        }

        private readonly IBusController systemBus;
        private readonly string backingFile;
        private readonly bool persist;
        private readonly byte[] flash;
        private readonly uint[] registers = new uint[RegisterCount];
        private byte status1;
        private bool writeEnable;

        private const int RegisterCount = 0x1000 / 4;
        private const int FlashSize = 4 * 1024 * 1024;
        private const byte WriteEnableLatch = 1 << 1;
        private const uint AccDone = 1;
        private const uint TimeoutOpEn = 1 << 3;
        private const uint SpiRead = 0;
        private const uint SpiWrite = 1;

        private const long RegOpEn = 0x00;
        private const long RegReqStart = 0x04;
        private const long RegReqClrIrq = 0x08;
        private const long RegReqClrOp = 0x0C;
        private const long RegIrqStatus = 0x10;
        private const long IrqStatusDma = 0x14;
        private const long IrqStatusSpi = 0x18;
        private const long IrqStatusXip = 0x1C;
        private const long SpiRw = 0x140;
        private const long SpiCmd = 0x144;
        private const long SpiAddr = 0x148;
        private const long SpiTtl = 0x150;
        private const long SpiAccDin = 0x160;
        private const long SpiAccDout = 0x164;
        private const long DmaTask0Addr = 0x210;

        private static readonly byte[] SfdpStub =
        {
            0x53, 0x46, 0x44, 0x50, 0x00, 0x01, 0x01, 0xff, 0x00, 0x00, 0x01, 0x09, 0x30, 0x00, 0x00, 0xff,
            0xc2, 0x00, 0x01, 0x04, 0x60, 0x00, 0x00, 0xff, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
            0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
            0xe5, 0x20, 0xf1, 0xff, 0xff, 0xff, 0xff, 0x01, 0x44, 0xeb, 0x08, 0x6b, 0x08, 0x3b, 0x80, 0xbb,
            0xee, 0xff, 0xff, 0xff, 0xff, 0xff, 0x00, 0xff, 0xff, 0xff, 0x00, 0xff, 0x0c, 0x20, 0x0f, 0x52,
            0x10, 0xd8, 0x00, 0xff, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
            0x00, 0x36, 0x00, 0x27, 0x04, 0xa2, 0xd5, 0xdc, 0x00, 0x00, 0xa0, 0xff, 0x80, 0x00, 0x00, 0x00,
        };
    }
}
