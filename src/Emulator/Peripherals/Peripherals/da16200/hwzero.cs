using Antmicro.Renode.Core;
using Antmicro.Renode.Core.Structure.Registers;
using Antmicro.Renode.Exceptions;
using Antmicro.Renode.Logging;
using Antmicro.Renode.Peripherals.Bus;
using Antmicro.Renode.Time;

namespace Antmicro.Renode.Peripherals
{
    [AllowedTranslations(AllowedTranslation.ByteToDoubleWord | AllowedTranslation.WordToDoubleWord)]
    public class HWZero : BasicDoubleWordPeripheral, IKnownSize
    {
        public HWZero(IMachine machine) : base(machine)
        {
            IRQ = new GPIO();
            systemBus = machine.SystemBus;
            DefineRegisters();
            Reset();
        }

        public override void Reset()
        {
            interruptStatus = false;
            address.Value = 0;
            length.Value = 0;
            seed.Value = 0;
            enable.Value = false;
            interruptEnable.Value = false;
            sleep.Value = false;
            phase0.Value = false;
            done.Value = false;

            IRQ.Unset();

            base.Reset();
        }

        public GPIO IRQ { get; }

        public long Size => 0x34;

        private void DefineRegisters()
        {
            Registers.Request.Define(this, name: "Request")
            .WithValueField(0, 4, name: "Operation", changeCallback: (_, value) => Op(value))
            .WithIgnoredBits(4, 28);

            Registers.Enable.Define(this, name: "Enable")
            .WithFlag(0, out enable, name: "Enable")
            .WithFlag(1, out interruptEnable, name: "InterruptEnable")
            .WithFlag(2, out sleep, name: "Sleep")
            .WithIgnoredBits(3, 5)
            .WithFlag(8, out phase0, name: "Phase0")
            .WithIgnoredBits(9, 23)
            .WithChangeCallback((_, value) =>
            {
                this.Log(LogLevel.Debug, "Enable register changed to {0}", value);
                this.Log(LogLevel.Debug, "Enable: {0}, InterruptEnable: {1}, Sleep: {2}, Phase0: {3}", enable.Value, interruptEnable.Value, sleep.Value, phase0.Value);
            });

            Registers.Address.Define(this, name: "Address")
            .WithValueField(0, 32, out address, name: "Address");

            Registers.Length.Define(this, name: "Length")
            .WithValueField(0, 32, out length, name: "Length");

            Registers.Seed.Define(this, name: "Seed")
            .WithValueField(0, 32, out seed, name: "Seed");

            Registers.Status.Define(this, name: "Status")
            .WithIgnoredBits(0, 31)
            .WithFlag(31, out done, FieldMode.Read, name: "Done", readCallback: ((_, value) =>
            {
                this.Log(LogLevel.Debug, "Done flag read: {0}", done.Value);
            }));
        }

        private void Op(ulong operation)
        {
            if(!enable.Value)
            {
                this.Log(LogLevel.Debug, "Operation ignored because HWZero is not enabled");
                return;
            }

            switch((Operation)operation)
            {
            case Operation.Clear:
                Clear();
                break;
            case Operation.Start:
                StartOperation();
                break;
            case Operation.Stop:
                operationId++;
                Complete();
                break;
            default:
                throw new ConstructionException($"Unknown operation: {operation}");
            }
        }

        private void StartOperation()
        {
            done.Value = false;

            // Registers hold word address and word count - 1; they are left untouched so the firmware can restart the job.
            var startAddress = address.Value << 2;
            var byteCount = (length.Value + 1) << 2;

            this.Log(LogLevel.Debug, "Starting operation at address 0x{0:X} with length 0x{1:X}", startAddress, byteCount);
            systemBus.WriteBytes(new byte[byteCount], startAddress);

            // Completion is deferred so that the firmware can reach its WFI before the interrupt arrives.
            var currentId = ++operationId;
            var delay = TimeInterval.FromMicroseconds(1 + (byteCount >> 7));
            machine.ScheduleAction(delay, _ =>
            {
                if(currentId == operationId)
                {
                    Complete();
                }
            }, "HWZero completion");
        }

        private void Complete()
        {
            done.Value = true;
            InterruptStatus = true;
        }

        private void Clear()
        {
            operationId++;
            this.Log(LogLevel.Debug, "Clearing HWZero");
            address.Value = 0;
            length.Value = 0;
            seed.Value = 0;
            done.Value = false;
            interruptStatus = false;
            UpdateInterrupt();
        }

        // The firmware ISR never touches the peripheral, so the interrupt is a pulse that the NVIC latches as pending.
        private void UpdateInterrupt()
        {
            if(interruptEnable.Value && interruptStatus)
            {
                this.Log(LogLevel.Debug, "IRQ pulse");
                IRQ.Set();
                IRQ.Unset();
            }
        }

        private bool InterruptStatus
        {
            get => interruptStatus;
            set
            {
                interruptStatus = value;
                UpdateInterrupt();
            }
        }

        private IValueRegisterField address;
        private IValueRegisterField length;
        private IValueRegisterField seed;
        private IFlagRegisterField enable;
        private IFlagRegisterField interruptEnable;
        private IFlagRegisterField done;
        private IFlagRegisterField sleep;
        private IFlagRegisterField phase0;
        private bool interruptStatus;
        private int operationId;
        private readonly IBusController systemBus;

        private enum Registers : long
        {
            Request = 0x0,
            Enable = 0x4,
            Address = 0x8,
            Length = 0xC,
            Seed = 0x10,
            Status = 0x14,
        }

        private enum Operation
        {
            Clear = 0x1,
            Start = 0x2,
            Stop = 0x4
        }
    }
}