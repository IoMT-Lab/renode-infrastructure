using Antmicro.Renode.Core;
using Antmicro.Renode.Core.Structure.Registers;
using Antmicro.Renode.Exceptions;
using Antmicro.Renode.Logging;
using Antmicro.Renode.Peripherals.Bus;
using Antmicro.Renode.Peripherals.IRQControllers;
using Antmicro.Renode.Peripherals.Timers;
using Antmicro.Renode.Time;

namespace Antmicro.Renode.Peripherals
{
    [AllowedTranslations(AllowedTranslation.ByteToDoubleWord | AllowedTranslation.WordToDoubleWord)]
    public class WatchDog : BasicDoubleWordPeripheral, IKnownSize, IGPIOSender
    {
        public WatchDog(IMachine machine, long frequency = 40000000, NVIC nvic = null) : base(machine)
        {
            this.nvic = nvic;
            IRQ = new GPIO();
            timer = new LimitTimer(machine.ClockSource, (ulong)frequency, this, "wdog", limit: 0xFFFFFFFFUL, direction: Direction.Descending, workMode: WorkMode.Periodic, enabled: false, eventEnabled: true);
            timer.LimitReached += OnLimitReached;
            DefineRegisters();
        }

        public override void Reset()
        {
            base.Reset();
            timer.Reset();
            timer.Limit = 0xFFFFFFFF;
            interruptRaised = false;
            resetPending = false;
            nmiAsserted = false;
            isLocked = false;
            UpdateInterrupts();
        }

        public GPIO IRQ { get; }

        public long Size => 0x1000;

        private void DefineRegisters()
        {
            Registers.Load.Define(this, 0xFFFFFFFF, name: "Load")
                .WithValueField(0, 32, name: "Load",
                    valueProviderCallback: _ => (ulong)timer.Limit,
                    writeCallback: (_, value) =>
                    {
                        if(isLocked)
                        {
                            return;
                        }
                        if(value == 0)
                        {
                            // The firmware derives the load value from the system clock registers; while those are unmodelled it reads 0
                            this.Log(LogLevel.Warning, "Watchdog load of 0 requested, using the maximum value instead");
                            value = 0xFFFFFFFF;
                        }
                        timer.Limit = value;
                        timer.Value = timer.Limit;
                        interruptRaised = false;
                        resetPending = false;
                        UpdateInterrupts();
                    });

            Registers.Value.Define(this, 0xFFFFFFFF, name: "Value")
                .WithValueField(0, 32, FieldMode.Read, name: "Value",
                    valueProviderCallback: _ => timer.Value);

            Registers.Control.Define(this, name: "Control")
                .WithFlag(0, name: "INTEN",
                    valueProviderCallback: _ => timer.Enabled,
                    writeCallback: (_, value) =>
                    {
                        if(isLocked)
                        {
                            return;
                        }
                        timer.Enabled = value;
                    })
                .WithFlag(1, out resetEnabled, name: "RESEN")
                .WithReservedBits(2, 30)
                .WithWriteCallback((_, __) => UpdateInterrupts());

            Registers.InterruptClear.Define(this, name: "InterruptClear")
                .WithValueField(0, 32, FieldMode.Write, name: "WDOGINTCLR",
                    writeCallback: (_, __) =>
                    {
                        if(isLocked)
                        {
                            return;
                        }
                        interruptRaised = false;
                        resetPending = false;
                        timer.Value = timer.Limit;
                        UpdateInterrupts();
                    });

            Registers.RIS.Define(this, name: "RIS")
                .WithFlag(0, FieldMode.Read, valueProviderCallback: _ => interruptRaised, name: "WDOGRIS")
                .WithReservedBits(1, 31);

            Registers.MIS.Define(this, name: "MIS")
                .WithFlag(0, FieldMode.Read, valueProviderCallback: _ => interruptRaised && timer.Enabled, name: "WDOGMIS")
                .WithReservedBits(1, 31);

            // 0x1ACCE551 unlocks; any other value locks. Reads return 1 when locked.
            Registers.Lock.Define(this, name: "Lock")
                .WithValueField(0, 32, name: "WDOGLOCK",
                    valueProviderCallback: _ => isLocked ? 1UL : 0UL,
                    writeCallback: (_, value) => isLocked = value != UnlockKey);

            Registers.ITCR.Define(this, name: "ITCR").WithReservedBits(0, 32);
            Registers.ITOP.Define(this, name: "ITOP").WithReservedBits(0, 32);
        }

        private void OnLimitReached()
        {
            if(interruptRaised)
            {
                // second timeout without servicing: the hardware would reset the system
                if(resetEnabled.Value && !resetPending)
                {
                    resetPending = true;
                    this.Log(LogLevel.Warning, "Watchdog reset triggered");
                    machine.RequestReset();

                }
                return;
            }
            interruptRaised = true;
            UpdateInterrupts();
        }

        private void UpdateInterrupts()
        {
            var active = interruptRaised && timer.Enabled;
            IRQ.Set(active);
            // The watchdog output is wired to the NMI, which cannot be targeted from a .repl connection
            if(active && !nmiAsserted)
            {
                nvic?.SetPendingIRQ(NmiExceptionNumber);
            }
            nmiAsserted = active;
        }

        private readonly NVIC nvic;
        private bool nmiAsserted;
        private readonly LimitTimer timer;
        private IFlagRegisterField resetEnabled;
        private bool interruptRaised;
        private bool resetPending;
        private bool isLocked;

        private const int NmiExceptionNumber = 2;
        private const ulong UnlockKey = 0x1ACCE551;

        private enum Registers : long
        {
            Load = 0x000,
            Value = 0x004,
            Control = 0x008,
            InterruptClear = 0x00C,
            RIS = 0x010,
            MIS = 0x014,
            Lock = 0xC00,
            ITCR = 0xF00,
            ITOP = 0xF04,
        }
    }
}
