using System;

using Antmicro.Renode.Core;
using Antmicro.Renode.Core.Structure.Registers;
using Antmicro.Renode.Exceptions;
using Antmicro.Renode.Logging;
using Antmicro.Renode.Peripherals.Bus;
using Antmicro.Renode.Time;

namespace Antmicro.Renode.Peripherals
{
    [AllowedTranslations(AllowedTranslation.ByteToDoubleWord | AllowedTranslation.WordToDoubleWord)]
    public class RTCIF : BasicDoubleWordPeripheral, IKnownSize
    {

        public RTCIF(IMachine machine, RTC rtc) : base(machine)
        {
            this.rtc = rtc;

            RTCInterrupt = new GPIO();
            BCFMInterrupt = new GPIO();
            ExpirationInterrupt = new GPIO();

            DefineRegisters();
            Reset();
        }

        public override void Reset()
        {
            Clear();
            RTCInterrupt.Unset();
            base.Reset();
        }

        public GPIO RTCInterrupt { get; }

        public GPIO BCFMInterrupt { get; }

        public GPIO ExpirationInterrupt { get; }

        public long Size => 0x1000;


        private void DefineRegisters()
        {
            Registers.Request.Define(this, name: "Request")
            .WithValueField(0, 4, name: "Request", changeCallback: (_, value) => HandleRequest(value))
            .WithIgnoredBits(4, 28);

            Registers.Enable.Define(this, name: "Enable")
            .WithFlag(0, out operationEnable, name: "OperationEnable")
            .WithFlag(1, out mirrorEnable, name: "MirrorEnable")
            .WithIgnoredBits(2, 30);

            Registers.InterfaceConfig.Define(this, name: "InterfaceConfig").WithIgnoredBits(0, 32);
            Registers.InterruptEnable.Define(this, name: "InterruptEnable")
            .WithFlag(0, out interruptEnable, name: "InterruptEnable")
            .WithIgnoredBits(1, 31);

            Registers.ClockInvert.Define(this, name: "ClockInvert").WithIgnoredBits(0, 32);
            Registers.ClockGranularityCycle.Define(this, name: "ClockGranularityCycle").WithIgnoredBits(0, 32);
            Registers.InterruptStatus.Define(this, name: "InterruptStatus")
            .WithFlag(0, out syncDone, mode: FieldMode.Read, name: "SyncDone")
            .WithIgnoredBits(1, 2)
            .WithFlag(3, out syncEnabled, mode: FieldMode.Read, name: "SyncEnabled")
            .WithIgnoredBits(4, 28);

            Registers.Mirror8040.Define(this, name: "Mirror8040").WithIgnoredBits(0, 32);
            Registers.FRCLow.Define(this, name: "FRCLow").WithValueField(0, 32, name: "FRCLow", mode: FieldMode.Read, valueProviderCallback: _ => mirrorValue & 0xFFFFFFFF);
            Registers.FRCHigh.Define(this, name: "FRCHigh").WithValueField(0, 32, mode: FieldMode.Read, name: "FRCHigh", valueProviderCallback: _ => (mirrorValue >> 32) & 0xFFFFFFFF);

            Registers.FRCStatus.Define(this, name: "FRCStatus").WithIgnoredBits(0, 32);
            Registers.BCFMRequest.Define(this, name: "BCFMRequest").WithIgnoredBits(0, 32);
            Registers.BCFMEnable.Define(this, name: "BCFMEnable").WithIgnoredBits(0, 32);
            Registers.BCFMTotalCycle.Define(this, name: "BCFMTotalCycle").WithIgnoredBits(0, 32);
            Registers.BCFMInterruptEnable.Define(this, name: "BCFMInterruptEnable").WithIgnoredBits(0, 32);
            Registers.BCFMInterruptStatus.Define(this, name: "BCFMInterruptStatus").WithIgnoredBits(0, 32);
            Registers.BCFMOperationStatus.Define(this, name: "BCFMOperationStatus").WithIgnoredBits(0, 32);
            Registers.ExpireTimerRequest.Define(this, name: "ExpireTimerRequest").WithIgnoredBits(0, 32);
            Registers.ExpireTimerInterruptEnable.Define(this, name: "ExpireTimerInterruptEnable").WithIgnoredBits(0, 32);
            Registers.ExpireTimerThresholdLow.Define(this, name: "ExpireTimerThresholdLow").WithIgnoredBits(0, 32);
            Registers.ExpireTimerThresholdHigh.Define(this, name: "ExpireTimerThresholdHigh").WithIgnoredBits(0, 32);
            Registers.ExpireTimerStatus.Define(this, name: "ExpireTimerStatus").WithIgnoredBits(0, 32);
        }

        private void HandleRequest(ulong value)
        {
            switch((Request)value)
            {
            case Request.Clear:
                Clear();
                break;
            case Request.ClearMirror:
                ClearMirror();
                break;
            case Request.ClearInterrupt:
                ClearInterrupt();
                break;
            case Request.LoadMirror:
                LoadMirror();
                break;
            default:
                throw new ConstructionException($"Unknown request: {value}");
            }
        }

        private void Clear()
        {
            ClearMirror();
            ClearInterrupt();
        }

        private void ClearMirror()
        {
            mirrorValue = 0;
        }

        private void ClearInterrupt()
        {
            syncDone.Value = false;
            syncEnabled.Value = false;
        }

        private void LoadMirror()
        {
            syncEnabled.Value = true;
            UpdateInterrupt();

            var delay = TimeInterval.FromMicroseconds(1);
            machine.ScheduleAction(delay, _ =>
            {
                CompleteMirror();
            }, "Load Mirror completion");
        }

        private void CompleteMirror()
        {
            mirrorValue = rtc.Value;
            syncDone.Value = true;
            UpdateInterrupt();
        }

        private void UpdateInterrupt()
        {
            if(interruptEnable.Value && (syncDone.Value || syncEnabled.Value))
            {
                this.Log(LogLevel.Debug, "IRQ pulse");
                RTCInterrupt.Set();
                RTCInterrupt.Unset();
            }

            // if(bcfmInterruptEnable.Value && bcfmInterruptStatus)
            // {
            //     this.Log(LogLevel.Debug, "BCFM IRQ pulse");
            //     BCFMInterrupt.Set();
            //     BCFMInterrupt.Unset();
            // }

            // if(expireTimerInterruptEnable.Value && expireTimerInterruptStatus)
            // {
            //     this.Log(LogLevel.Debug, "Expire Timer IRQ pulse");
            //     ExpirationInterrupt.Set();
            //     ExpirationInterrupt.Unset();
            // }
        }

        private bool BCFMInterruptStatus
        {
            get => bcfmInterruptStatus;
            set
            {
                bcfmInterruptStatus = value;
                UpdateInterrupt();
            }
        }

        private bool ExpireTimerInterruptStatus
        {
            get => expireTimerInterruptStatus;
            set
            {
                expireTimerInterruptStatus = value;
                UpdateInterrupt();
            }
        }

        private readonly RTC rtc;
        private IFlagRegisterField operationEnable;
        private IFlagRegisterField mirrorEnable;
        private IFlagRegisterField interruptEnable;
        private IFlagRegisterField bcfmInterruptEnable;
        private IFlagRegisterField expireTimerInterruptEnable;

        private IFlagRegisterField syncDone;
        private IFlagRegisterField syncEnabled;
        private bool bcfmInterruptStatus;
        private bool expireTimerInterruptStatus;
        private ulong mirrorValue;

        private enum Registers : long
        {
            Request = 0x00,
            Enable = 0x04,
            InterfaceConfig = 0x08,
            InterruptEnable = 0x0C,
            ClockInvert = 0x10,
            ClockGranularityCycle = 0x14,
            // Reserved
            // Reserved
            InterruptStatus = 0x20,
            Mirror8040 = 0x24,
            FRCLow = 0x28,
            FRCHigh = 0x2C,
            FRCStatus = 0x30,
            // Reserved
            // Reserved
            // Reserved
            BCFMRequest = 0x40,
            BCFMEnable = 0x44,
            BCFMTotalCycle = 0x48,
            BCFMInterruptEnable = 0x4C,
            BCFMInterruptStatus = 0x50,
            BCFMOperationStatus = 0x54,
            // Reserved
            // Reserved
            ExpireTimerRequest = 0x60,
            ExpireTimerInterruptEnable = 0x64,
            ExpireTimerThresholdLow = 0x68,
            ExpireTimerThresholdHigh = 0x6C,
            ExpireTimerStatus = 0x70
        }

        private enum Request
        {
            Clear = 0x1,
            ClearMirror = 0x2,
            ClearInterrupt = 0x4,
            LoadMirror = 0x8
        }
    }
}