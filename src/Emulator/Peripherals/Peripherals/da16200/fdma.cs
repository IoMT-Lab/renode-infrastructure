using System;

using Antmicro.Renode.Core;
using Antmicro.Renode.Logging;
using Antmicro.Renode.Peripherals.Bus;

namespace Antmicro.Renode.Peripherals
{
    // Minimal 4-channel fast DMA: transfers complete synchronously when REQCH is written and
    // completion is only reported through the status/history registers (no interrupt is raised).
    public class FDMA : IDoubleWordPeripheral, IKnownSize
    {
        public FDMA(IMachine machine)
        {
            systemBus = machine.GetSystemBus(this);
            IRQ = new GPIO();
            channels = new Channel[ChannelCount];
            Reset();
        }

        public void Reset()
        {
            for(var i = 0; i < ChannelCount; i++)
            {
                channels[i] = new Channel();
            }
            reqHold = 0;
            reqIrq = 0;
            reqOp = 0;
            reqCh = 0;
            status = 0;
            chLliSize = 0;
            history0 = 0;
            IRQ.Unset();
        }

        public uint ReadDoubleWord(long offset)
        {
            if(offset < 0x100)
            {
                switch(offset)
                {
                case 0x00: return reqHold;
                case 0x04: return reqIrq;
                case 0x08: return reqOp;
                case 0x0C: return reqCh;
                case 0x10: return status;
                case 0x14: return chLliSize;
                case 0x20: return history0;
                default: return 0;
                }
            }

            if(!TryGetChannel(offset, out var index, out var register))
            {
                return 0;
            }
            var channel = channels[index];
            switch(register)
            {
            case 0x00: return channel.Cfg;
            case 0x04: return channel.Ctl;
            case 0x08: return channel.Src;
            case 0x0C: return channel.Dst;
            case 0x10: return channel.LliBase;
            case 0x14: return channel.LliNum;
            case 0x18: return channel.LliIndex;
            case 0x20: return channel.LliStatus;
            default: return 0;
            }
        }

        public void WriteDoubleWord(long offset, uint value)
        {
            if(offset < 0x100)
            {
                WriteControl(offset, value);
                return;
            }

            if(!TryGetChannel(offset, out var index, out var register))
            {
                return;
            }
            var channel = channels[index];
            switch(register)
            {
            case 0x00: channel.Cfg = value; break;
            case 0x04: channel.Ctl = value; break;
            case 0x08: channel.Src = value; break;
            case 0x0C: channel.Dst = value; break;
            case 0x10: channel.LliBase = value; break;
            case 0x14: channel.LliNum = value; break;
            case 0x18: channel.LliIndex = value; break;
            case 0x20: channel.LliStatus = value; break;
            }
        }

        public GPIO IRQ { get; }

        public long Size => 0x500;

        private void WriteControl(long offset, uint value)
        {
            switch(offset)
            {
            case 0x00:
                reqHold = value;
                break;
            case 0x04:
                reqIrq = value;
                if((value & (1u << 8)) != 0)
                {
                    status &= ~(0x3Fu << StatusIrqShift);
                    history0 = 0;
                }
                if((value & (1u << 5)) != 0)
                {
                    status &= ~(1u << (StatusIrqShift + 5));
                }
                if((value & (1u << 4)) != 0)
                {
                    status &= ~(1u << (StatusIrqShift + 4));
                }
                status &= ~((value & ChannelMask) << StatusIrqShift);
                break;
            case 0x08:
                reqOp = value;
                if((value & 1) == 0)
                {
                    status &= ~(0x3Fu << StatusIrqShift);
                    status &= ~(3u << StatusOpShift);
                    IRQ.Unset();
                }
                break;
            case 0x0C:
                reqCh = value;
                if((reqOp & 1) != 0)
                {
                    RunChannels(value & ChannelMask);
                }
                break;
            case 0x14:
                chLliSize = value;
                break;
            }
        }

        private void RunChannels(uint mask)
        {
            if(mask == 0)
            {
                return;
            }
            status = (status & ~(3u << StatusOpShift)) | (1u << StatusOpShift);
            for(var i = 0; i < ChannelCount; i++)
            {
                if((mask & (1u << i)) != 0)
                {
                    Transfer(i);
                }
            }
            status &= ~(3u << StatusOpShift);
        }

        private void Transfer(int index)
        {
            var channel = channels[index];
            var length = (channel.Cfg & 0xFFFFF) + 1;
            var srcWidth = 1 << (int)((channel.Cfg >> 24) & 3);
            var dstWidth = 1 << (int)((channel.Cfg >> 28) & 3);
            var step = (uint)Math.Max(srcWidth, dstWidth);
            var srcIncrement = ((channel.Cfg >> 27) & 1) != 0;
            var dstIncrement = ((channel.Cfg >> 31) & 1) != 0;
            ulong src = channel.Src;
            ulong dst = channel.Dst;

            if(srcIncrement && dstIncrement)
            {
                var block = systemBus.ReadBytes(src, (int)length);
                systemBus.WriteBytes(block, dst);
            }
            else
            {
                for(uint copied = 0; copied < length; copied += step)
                {
                    var chunk = (int)Math.Min(step, length - copied);
                    var buffer = systemBus.ReadBytes(src, chunk);
                    systemBus.WriteBytes(buffer, dst);
                    if(srcIncrement)
                    {
                        src += (ulong)chunk;
                    }
                    if(dstIncrement)
                    {
                        dst += (ulong)chunk;
                    }
                }
            }

            status |= 1u << (StatusIrqShift + index);
            history0 = (uint)(index + 1);

            // Firmware that waits on a software LLI object expects its callback parameter word to be set to TRUE.
            if(channel.LliBase != 0)
            {
                var callback = systemBus.ReadDoubleWord(channel.LliBase + 16UL);
                var parameter = systemBus.ReadDoubleWord(channel.LliBase + 20UL);
                if(callback != 0 && parameter != 0)
                {
                    systemBus.WriteDoubleWord(parameter, 1);
                }
            }
        }

        private bool TryGetChannel(long offset, out int index, out long register)
        {
            index = (int)(offset / 0x100) - 1;
            register = offset % 0x100;
            return index >= 0 && index < ChannelCount;
        }

        private readonly IBusController systemBus;
        private readonly Channel[] channels;
        private uint reqHold;
        private uint reqIrq;
        private uint reqOp;
        private uint reqCh;
        private uint status;
        private uint chLliSize;
        private uint history0;

        private const int ChannelCount = 4;
        private const uint ChannelMask = 0xF;
        private const int StatusIrqShift = 16;
        private const int StatusOpShift = 24;

        private class Channel
        {
            public uint Cfg;
            public uint Ctl;
            public uint Src;
            public uint Dst;
            public uint LliBase;
            public uint LliNum;
            public uint LliIndex;
            public uint LliStatus;
        }
    }
}
