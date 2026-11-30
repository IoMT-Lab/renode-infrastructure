using Antmicro.Renode.Core;
using Antmicro.Renode.Core.Structure.Registers;
using Antmicro.Renode.Exceptions;
using Antmicro.Renode.Logging;
using Antmicro.Renode.Peripherals.Bus;
using Antmicro.Renode.Peripherals.Timers;
using Antmicro.Renode.Time;

namespace Antmicro.Renode.Peripherals
{
    [AllowedTranslations(AllowedTranslation.ByteToDoubleWord | AllowedTranslation.WordToDoubleWord)]
    public class RTC : BasicDoubleWordPeripheral, IKnownSize
    {
        public RTC(IMachine machine) : base(machine)
        {
            systemBus = machine.SystemBus;
            timer = new ComparingTimer(machine.ClockSource, 32000000, this, "RTC", enabled: true);
            DefineRegisters();
        }

        public ulong Value
        {
            get
            {

                if(systemBus.TryGetCurrentCPU(out var cpu))
                {
                    // being here means we are on the CPU thread
                    cpu.SyncTime();
                }
                else
                {
                    this.Log(LogLevel.Noisy, "Couldn't synchronize time: returned value might lack precision");
                }
                return timer.Value;
            }
        }

        public long Size => 0x1000;

        // Free-running 32.768 kHz counter derived from virtual time
        private ulong CounterTicks()
        {
            if(systemBus.TryGetCurrentCPU(out var cpu))
            {
                cpu.SyncTime();
            }
            return (ulong)(machine.LocalTimeSource.ElapsedVirtualTime.TotalMilliseconds * 32.768);
        }

        private void DefineRegisters()
        {
            Registers.WakeupCounter0.Define(this, name: "WakeupCounter0").WithIgnoredBits(0, 32);
            Registers.WakeupCounter1.Define(this, name: "WakeupCounter1").WithIgnoredBits(0, 32);
            Registers.GpioWakeupConfig.Define(this, name: "GpioWakeupConfig").WithIgnoredBits(0, 32);
            Registers.GpioWakeupControl.Define(this, name: "GpioWakeupControl").WithIgnoredBits(0, 32);
            Registers.RtcControl.Define(this, name: "RtcControl").WithIgnoredBits(0, 32);
            Registers.XtalControl.Define(this, name: "XtalControl").WithIgnoredBits(0, 32);
            Registers.RetentionControl.Define(this, name: "RetentionControl").WithIgnoredBits(0, 32);
            Registers.DcPowerControl.Define(this, name: "DcPowerControl").WithIgnoredBits(0, 32);
            Registers.LdoControl.Define(this, name: "LdoControl").WithIgnoredBits(0, 32);
            Registers.WakeupSource.Define(this, name: "WakeupSource").WithIgnoredBits(0, 32);
            Registers.Counter0.Define(this, name: "Counter0").WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => CounterTicks() & 0xFFFFFFFF);
            Registers.Counter1.Define(this, name: "Counter1").WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => (CounterTicks() >> 32) & 0xF);
            Registers.LdoStatus.Define(this, name: "LdoStatus").WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => 0x3F08);
            Registers.LdoPowerControl.Define(this, name: "LdoPowerControl").WithIgnoredBits(0, 32);
            Registers.BorCircuit.Define(this, name: "BorCircuit").WithIgnoredBits(0, 32);
            Registers.WatchdogCounter.Define(this, name: "WatchdogCounter").WithIgnoredBits(0, 32);
            Registers.AuxAdcControl.Define(this, name: "AuxAdcControl").WithIgnoredBits(0, 32);
            Registers.AuxAdcThreshold10.Define(this, name: "AuxAdcThreshold10").WithIgnoredBits(0, 32);
            Registers.AuxAdcThreshold32.Define(this, name: "AuxAdcThreshold32").WithIgnoredBits(0, 32);
            Registers.AuxAdcSampleNumber.Define(this, name: "AuxAdcSampleNumber").WithIgnoredBits(0, 32);
            Registers.AuxAdcTimerControl.Define(this, name: "AuxAdcTimerControl").WithIgnoredBits(0, 32);
            Registers.PulseCounterControl.Define(this, name: "PulseCounterControl").WithIgnoredBits(0, 32);
            Registers.PulseCounterThreshold.Define(this, name: "PulseCounterThreshold").WithIgnoredBits(0, 32);
            Registers.PulseCounterValue.Define(this, name: "PulseCounterValue").WithIgnoredBits(0, 32);
        }

        private readonly IBusController systemBus;
        private readonly ComparingTimer timer;

        private enum Registers : long
        {
            WakeupCounter0 = 0x0,
            WakeupCounter1 = 0x4,
            GpioWakeupConfig = 0x8,
            GpioWakeupControl = 0xC,
            RtcControl = 0x10,
            XtalControl = 0x14,
            RetentionControl = 0x18,
            DcPowerControl = 0x1C,
            LdoControl = 0x20,
            // Reserved
            WakeupSource = 0x28,
            // Reserved
            // Reserved
            // Reserved
            Counter0 = 0x38,
            Counter1 = 0x3C,
            LdoStatus = 0x40,
            LdoPowerControl = 0x44,
            // Reserved
            BorCircuit = 0x4C,
            // Reserved
            // Reserved
            // Reserved
            WatchdogCounter = 0x5C,
            AuxAdcControl = 0x60,
            AuxAdcThreshold10 = 0x64,
            AuxAdcThreshold32 = 0x68,
            AuxAdcSampleNumber = 0x6C,
            AuxAdcTimerControl = 0x70,
            PulseCounterControl = 0x74,
            PulseCounterThreshold = 0x78,
            PulseCounterValue = 0x7C
        }
    }
}