using System;

using Antmicro.Renode.Core;
using Antmicro.Renode.Logging;

namespace Antmicro.Renode.Peripherals
{
    // I2C master with an MC3672 accelerometer behind it; models only the register-pointer read/write flow the SDK driver uses.
    public class DA16200_I2C : RegisterShim
    {
        public DA16200_I2C(IMachine machine) : base(machine, 0x1000)
        {
            IRQ = new GPIO();
            ResetDevice();
        }

        public override void Reset()
        {
            base.Reset();
            ResetDevice();
        }

        // Queues an accelerometer sample, e.g. "i2c PushSample 100 -50 1000" from the monitor
        public void PushSample(short x, short y, short z)
        {
            if(sampleCount >= FifoDepth)
            {
                this.Log(LogLevel.Warning, "Accelerometer FIFO full, dropping sample");
                return;
            }
            var slot = sampleFifo[sampleTail];
            slot[0] = (byte)x;
            slot[1] = (byte)(x >> 8);
            slot[2] = (byte)y;
            slot[3] = (byte)(y >> 8);
            slot[4] = (byte)z;
            slot[5] = (byte)(z >> 8);
            sampleTail = (sampleTail + 1) % FifoDepth;
            sampleCount++;
            deviceRegs[RegIntrS] = 0x01;
            UpdateStatus1();
        }

        public override uint ReadDoubleWord(long offset)
        {
            switch(offset)
            {
            case StatusRegister:
                return status;
            case DataRegister:
                var value = rxPos < rxLen ? rxBuf[rxPos++] : (byte)0;
                if(rxPos >= rxLen)
                {
                    status &= ~StatusRne;
                }
                return value;
            default:
                return Load(offset, 4);
            }
        }

        public override void WriteDoubleWord(long offset, uint value)
        {
            Store(offset, value, 4);
            switch(offset)
            {
            case DataRegister:
                if(txLen < txBuf.Length)
                {
                    txBuf[txLen++] = (byte)value;
                }
                status |= StatusBusy;
                status &= ~(StatusWrDone | StatusRdDone);
                if(pendingReadLength > 0)
                {
                    PrepareRead(pendingReadLength);
                }
                break;
            case MscRegister:
                if((value & MaskRdDone) == 0 && txLen > 0)
                {
                    CommitWrite();
                }
                break;
            case RdLenRegister:
                pendingReadLength = (int)(value & 0xFFFF);
                break;
            case IcrRegister:
                status &= ~(StatusWrDone | StatusRdDone);
                break;
            }
        }

        public GPIO IRQ { get; }

        private void ResetDevice()
        {
            status = StatusTfe | StatusTnf;
            txLen = 0;
            rxLen = 0;
            rxPos = 0;
            pendingReadLength = 0;
            regPtr = 0;
            sampleHead = 0;
            sampleTail = 0;
            sampleCount = 0;
            sampleThreshold = 1;
            Array.Clear(deviceRegs, 0, deviceRegs.Length);
            deviceRegs[RegChipId] = 0x71;
            deviceRegs[RegStatus1] = StatusFifoEmpty;
            deviceRegs[RegFeatureC1] = 0x40;
            deviceRegs[RegXoutLsb] = 0x01;
            deviceRegs[RegXoutLsb + 2] = 0x02;
            deviceRegs[RegXoutLsb + 4] = 0x03;
        }

        private void UpdateStatus1()
        {
            var status1 = (byte)(deviceRegs[RegStatus1] & ~(StatusFifoEmpty | StatusFifoThreshold));
            if(sampleCount == 0)
            {
                status1 |= StatusFifoEmpty;
            }
            if(sampleCount >= sampleThreshold)
            {
                status1 |= StatusFifoThreshold;
                PulseIrq();
            }
            deviceRegs[RegStatus1] = status1;
        }

        private bool PopSample(byte[] output)
        {
            if(sampleCount == 0)
            {
                return false;
            }
            Array.Copy(sampleFifo[sampleHead], output, SampleBytes);
            sampleHead = (sampleHead + 1) % FifoDepth;
            sampleCount--;
            UpdateStatus1();
            return true;
        }

        private void PulseIrq()
        {
            IRQ.Set(true);
            IRQ.Set(false);
        }

        private void CommitWrite()
        {
            regPtr = txBuf[0];
            for(var i = 1; i < txLen; i++)
            {
                deviceRegs[regPtr++] = txBuf[i];
            }
            txLen = 0;
            status = (status & ~StatusBusy) | StatusTfe | StatusTnf | StatusWrDone;
            PulseIrq();
        }

        private void PrepareRead(int length)
        {
            var startReg = regPtr;
            if(txLen > 0)
            {
                regPtr = txBuf[0];
                startReg = regPtr;
            }
            txLen = 0;
            pendingReadLength = 0;

            if(startReg == RegXoutLsb && length >= SampleBytes)
            {
                var sample = new byte[SampleBytes];
                if(PopSample(sample))
                {
                    Array.Copy(sample, 0, deviceRegs, RegXoutLsb, SampleBytes);
                }
                else
                {
                    Array.Clear(deviceRegs, RegXoutLsb, SampleBytes);
                    UpdateStatus1();
                }
            }

            rxLen = Math.Min(length, rxBuf.Length);
            rxPos = 0;
            for(var i = 0; i < rxLen; i++)
            {
                rxBuf[i] = deviceRegs[(byte)(regPtr + i)];
            }
            regPtr = (byte)(regPtr + rxLen);

            // Reading INTR_S clears the interrupt source
            if(startReg == RegIntrS)
            {
                deviceRegs[RegIntrS] = 0x00;
            }

            status = (status & ~StatusBusy) | StatusTfe | StatusTnf | StatusRdDone | (rxLen != 0 ? StatusRne : 0);
            PulseIrq();
        }

        private readonly byte[] deviceRegs = new byte[256];
        private readonly byte[] txBuf = new byte[64];
        private readonly byte[] rxBuf = new byte[256];
        private readonly byte[][] sampleFifo = CreateFifo();
        private uint status;
        private byte regPtr;
        private int txLen;
        private int rxLen;
        private int rxPos;
        private int pendingReadLength;
        private int sampleHead;
        private int sampleTail;
        private int sampleCount;
        private int sampleThreshold;

        private static byte[][] CreateFifo()
        {
            var fifo = new byte[FifoDepth][];
            for(var i = 0; i < FifoDepth; i++)
            {
                fifo[i] = new byte[SampleBytes];
            }
            return fifo;
        }

        private const int FifoDepth = 64;
        private const int SampleBytes = 6;

        private const long DataRegister = 0x08;
        private const long StatusRegister = 0x0C;
        private const long MscRegister = 0x14;
        private const long IcrRegister = 0x20;
        private const long RdLenRegister = 0x2C;

        private const uint StatusBusy = 1u << 15;
        private const uint StatusWrDone = 1u << 5;
        private const uint StatusRdDone = 1u << 4;
        private const uint StatusRne = 1u << 2;
        private const uint StatusTnf = 1u << 1;
        private const uint StatusTfe = 1u << 0;
        private const uint MaskRdDone = 1u << 5;

        private const int RegXoutLsb = 0x02;
        private const int RegStatus1 = 0x08;
        private const int RegIntrS = 0x09;
        private const int RegFeatureC1 = 0x0D;
        private const int RegChipId = 0x18;
        private const byte StatusFifoEmpty = 0x10;
        private const byte StatusFifoThreshold = 0x40;
    }
}
