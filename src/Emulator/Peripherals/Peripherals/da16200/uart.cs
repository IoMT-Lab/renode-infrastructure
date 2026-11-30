using Antmicro.Renode.Core;
using Antmicro.Renode.Logging;
using Antmicro.Renode.Peripherals.Bus;

namespace Antmicro.Renode.Peripherals.UART
{
    [AllowedTranslations(AllowedTranslation.ByteToDoubleWord | AllowedTranslation.WordToDoubleWord)]
    public class DA16200_UART : UARTBase, IDoubleWordPeripheral, IKnownSize
    {
        public DA16200_UART(IMachine machine) : base(machine)
        {
            IRQ = new GPIO();
        }

        public override void Reset()
        {
            base.Reset();
            System.Array.Clear(registers, 0, registers.Length);
            UpdateInterrupts();
        }

        public uint ReadDoubleWord(long offset)
        {
            switch(offset)
            {
            case DataRegister:
                if(!TryGetCharacter(out var character))
                {
                    return 0;
                }
                return character;
            case FlagRegister:
                return GetFlags();
            default:
                return registers[Index(offset)];
            }
        }

        public void WriteDoubleWord(long offset, uint value)
        {
            switch(offset)
            {
            case DataRegister:
                TransmitCharacter((byte)value);
                break;
            case StatusClearRegister:
            case IntClearRegister:
                registers[Index(IntRawRegister)] &= ~(value & IntAll);
                UpdateInterrupts();
                break;
            case IntMaskRegister:
            case FifoLevelRegister:
                registers[Index(offset)] = value;
                UpdateInterrupts();
                break;
            default:
                registers[Index(offset)] = value;
                break;
            }
        }

        public GPIO IRQ { get; }

        public long Size => 0x1000;

        public override uint BaudRate => 115200;

        public override Bits StopBits => Bits.One;

        public override Parity ParityBit => Parity.None;

        protected override void CharWritten()
        {
            UpdateInterrupts();
        }

        protected override void QueueEmptied()
        {
            UpdateInterrupts();
        }

        private static int Index(long offset)
        {
            return (int)((offset >> 2) & (registers_count - 1));
        }

        private uint GetFlags()
        {
            var flags = RxFifoEmpty | TxFifoEmpty;
            if(Count != 0)
            {
                flags &= ~RxFifoEmpty;
            }
            if(Count >= RxFifoDepth)
            {
                flags |= RxFifoFull;
            }
            return flags;
        }

        private uint RxThreshold()
        {
            switch((registers[Index(FifoLevelRegister)] & RxLevelMask) >> RxLevelShift)
            {
            case 0: return 4;
            case 1: return 8;
            case 2: return 16;
            case 3: return 24;
            case 4: return 28;
            default: return 1;
            }
        }

        private void UpdateInterrupts()
        {
            var raw = registers[Index(IntRawRegister)] & ~(IntReceive | IntTimeout);
            if(Count >= RxThreshold())
            {
                raw |= IntReceive;
            }
            // The SDK driver relies on the RX timeout interrupt to collect bytes below the FIFO threshold
            if(Count > 0)
            {
                raw |= IntTimeout;
            }
            registers[Index(IntRawRegister)] = raw;
            var active = raw & registers[Index(IntMaskRegister)];
            registers[Index(IntRegister)] = active;
            IRQ.Set(active != 0);
        }

        private readonly uint[] registers = new uint[registers_count];

        private const int registers_count = 0x1000 / 4;
        private const int RxFifoDepth = 256;

        private const long DataRegister = 0x00;
        private const long StatusClearRegister = 0x04;
        private const long FlagRegister = 0x18;
        private const long FifoLevelRegister = 0x34;
        private const long IntMaskRegister = 0x38;
        private const long IntRawRegister = 0x3C;
        private const long IntRegister = 0x40;
        private const long IntClearRegister = 0x44;

        private const uint IntReceive = 0x10;
        private const uint IntTimeout = 0x40;
        private const uint IntAll = 0x7F0;
        private const uint RxFifoEmpty = 0x10;
        private const uint RxFifoFull = 0x40;
        private const uint TxFifoEmpty = 0x80;
        private const uint RxLevelMask = 0x38;
        private const int RxLevelShift = 3;
    }
}
