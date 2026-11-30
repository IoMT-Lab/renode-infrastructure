using System;
using System.Diagnostics;
using System.Globalization;

using Antmicro.Renode.Core;
using Antmicro.Renode.Exceptions;
using Antmicro.Renode.Logging;
using Antmicro.Renode.Peripherals.Bus;

namespace Antmicro.Renode.Peripherals
{
    // Plain byte-addressable register storage. Reads return what was last written, optionally starting from
    // preset values given as "offset=value[/width]" entries separated by ';' (width in bytes, default 4).
    public class RegisterShim : IBytePeripheral, IWordPeripheral, IDoubleWordPeripheral, IKnownSize
    {
        public RegisterShim(IMachine machine, long size, string presets = null)
        {
            this.presets = presets;
            Size = size;
            data = new byte[size];
            ApplyPresets();
        }

        public virtual void Reset()
        {
            Array.Clear(data, 0, data.Length);
            ApplyPresets();
        }

        public virtual byte ReadByte(long offset)
        {
            var value = InRange(offset, 1) ? data[offset] : (byte)0;
            this.Log(LogLevel.Noisy, "ReadByte: 0x{0:X} = 0x{1:X}, {2}", offset, value, GetCallerSymbol(this.GetMachine()));
            return value;
        }

        public virtual void WriteByte(long offset, byte value)
        {
            this.Log(LogLevel.Noisy, "WriteByte: 0x{0:X} = 0x{1:X}, {2}", offset, value, GetCallerSymbol(this.GetMachine()));
            if(InRange(offset, 1))
            {
                data[offset] = value;
            }
        }

        public virtual ushort ReadWord(long offset)
        {
            this.Log(LogLevel.Noisy, "ReadWord: 0x{0:X}", offset);
            return (ushort)Load(offset, 2);
        }

        public virtual void WriteWord(long offset, ushort value)
        {
            this.Log(LogLevel.Noisy, "WriteWord: 0x{0:X} = 0x{1:X}, {2}", offset, value, GetCallerSymbol(this.GetMachine()));
            Store(offset, value, 2);
        }

        public virtual uint ReadDoubleWord(long offset)
        {
            this.Log(LogLevel.Noisy, "ReadDoubleWord: 0x{0:X}", offset);
            return Load(offset, 4);
        }

        public virtual void WriteDoubleWord(long offset, uint value)
        {
            this.Log(LogLevel.Noisy, "WriteDoubleWord: 0x{0:X} = 0x{1:X}, {2}", offset, value, GetCallerSymbol(this.GetMachine()));
            Store(offset, value, 4);
        }

        public long Size { get; }

        protected uint Load(long offset, int width)
        {
            var result = 0u;
            if(!InRange(offset, width))
            {
                return result;
            }
            for(var i = 0; i < width; i++)
            {
                result |= (uint)data[offset + i] << (8 * i);
            }
            return result;
        }

        protected void Store(long offset, uint value, int width)
        {
            if(!InRange(offset, width))
            {
                return;
            }
            for(var i = 0; i < width; i++)
            {
                data[offset + i] = (byte)(value >> (8 * i));
            }
        }

        protected readonly byte[] data;

        private bool InRange(long offset, int width)
        {
            return offset >= 0 && offset + width <= data.Length;
        }

        private void ApplyPresets()
        {
            if(string.IsNullOrWhiteSpace(presets))
            {
                return;
            }
            foreach(var entry in presets.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var width = 4;
                var text = entry.Trim();
                var slash = text.IndexOf('/');
                if(slash >= 0)
                {
                    width = int.Parse(text.Substring(slash + 1), CultureInfo.InvariantCulture);
                    text = text.Substring(0, slash);
                }
                var parts = text.Split('=');
                if(parts.Length != 2)
                {
                    throw new ConstructionException($"Invalid preset '{entry}', expected offset=value[/width]");
                }
                Store(ParseNumber(parts[0]), (uint)ParseNumber(parts[1]), width);
            }
        }

        private static long ParseNumber(string text)
        {
            text = text.Trim();
            if(text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            {
                return Convert.ToInt64(text.Substring(2), 16);
            }
            return long.Parse(text, CultureInfo.InvariantCulture);
        }

        private static string GetCallerSymbol(IMachine machine)
        {
            var pc = machine.SystemBus.GetCurrentCPU().PC;
            return machine.SystemBus.FindSymbolAt(pc);
        }

        private readonly string presets;
    }
}
