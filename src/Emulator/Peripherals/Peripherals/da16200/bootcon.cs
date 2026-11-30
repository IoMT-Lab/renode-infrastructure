using Antmicro.Renode.Core;
using Antmicro.Renode.Core.Structure.Registers;
using Antmicro.Renode.Exceptions;
using Antmicro.Renode.Logging;
using Antmicro.Renode.Peripherals.Bus;
using Antmicro.Renode.Time;

namespace Antmicro.Renode.Peripherals
{
    [AllowedTranslations(AllowedTranslation.ByteToDoubleWord | AllowedTranslation.WordToDoubleWord)]
    public class BootCon : BasicDoubleWordPeripheral, IKnownSize
    {
        public BootCon(IMachine machine) : base(machine)
        {
            DefineRegisters();
        }

        public long Size => 0x1000;

        private void DefineRegisters()
        {
            // CHIP_ID: chip name 0xFC9050 in bits 31:8, ASIC, version 0, revision 0
            Registers.ChipId.Define(this, 0xFC905000)
                .WithValueField(0, 32, FieldMode.Read, name: "CHIP_ID");

            // Byte 1: BOOT_RESET_INFO (power-on reset), byte 2: BOOT_TYPE
            Registers.BootInfo.Define(this)
                .WithReservedBits(0, 8)
                .WithValueField(8, 8, FieldMode.Read, valueProviderCallback: _ => ResetPowerOn, name: "BOOT_RESET_INFO")
                .WithValueField(16, 8, FieldMode.Read, valueProviderCallback: _ => BootTxMode, name: "BOOT_TYPE")
                .WithReservedBits(24, 8);

            // Reports non-stacked flash by default
            Registers.StackFlashInfo.Define(this, 0x30)
                .WithValueField(0, 32, name: "StackFlash_info");

            Registers.CpuResetMan.Define(this)
                .WithFlag(0, name: "CPU_RESET_MAN", writeCallback: (_, value) =>
                {
                    if(value)
                    {
                        RequestSystemReset("manual");
                    }
                })
                .WithReservedBits(1, 31);

            Registers.CpuResetAuto.Define(this)
                .WithFlag(0, FieldMode.Write, name: "CPU_RESET_AUTO", writeCallback: (_, value) =>
                {
                    if(value)
                    {
                        RequestSystemReset("auto");
                    }
                })
                .WithReservedBits(1, 31);

            Registers.PhyResetMan.Define(this).WithValueField(0, 32, name: "PHY_RESET_MAN");
            Registers.SwBinInfo.Define(this).WithValueField(0, 32, name: "SW_Bin_Info");
            Registers.IrqTestSw.Define(this).WithValueField(0, 32, FieldMode.Write, name: "IRQ_Test_SW");

            Registers.MpRemap0.Define(this).WithValueField(0, 32, name: "MP_Remap0");
            Registers.MpRemap1.Define(this).WithValueField(0, 32, name: "MP_Remap1");
            Registers.MpRemap2.Define(this).WithValueField(0, 32, name: "MP_Remap2");
            Registers.SP5RemapC.Define(this).WithValueField(0, 32, name: "SP_5_Remap_C");

            Registers.MonSel8040.Define(this).WithValueField(0, 32, name: "mon_sel_8040");
            for(var i = 0; i < 3; i++)
            {
                (Registers.TestFeaturePeri0 + 4 * i).Define(this).WithValueField(0, 32, name: $"test_feature_peri{i}");
                (Registers.TestFeatureLmac0 + 4 * i).Define(this).WithValueField(0, 32, name: $"test_feature_lmac{i}");
            }
            Registers.TestResultPeri.Define(this).WithValueField(0, 32, FieldMode.Read, name: "test_result_peri");
            Registers.TestResultLmac.Define(this).WithValueField(0, 32, FieldMode.Read, name: "test_result_lmac");

            Registers.ChEnDma.Define(this).WithValueField(0, 32, name: "ch_en_dma");
            Registers.SelUDmaKDma.Define(this).WithValueField(0, 32, name: "sel_uDMA_kDMA");
            Registers.ChEnBreq.Define(this).WithValueField(0, 32, name: "ch_en_breq");
            Registers.ChEnSreq.Define(this).WithValueField(0, 32, name: "ch_en_sreq");
        }

        private void RequestSystemReset(string kind)
        {
            this.Log(LogLevel.Warning, "CPU {0} reset requested, resetting the machine", kind);
            machine.RequestReset();
        }

        private const ulong ResetPowerOn = 0x0;
        private const ulong BootTxMode = 0x0;

        private enum Registers : long
        {
            ChipId = 0x00,
            BootInfo = 0x04,
            StackFlashInfo = 0x08,
            CpuResetMan = 0x10,
            CpuResetAuto = 0x14,
            PhyResetMan = 0x18,
            SwBinInfo = 0x20,
            IrqTestSw = 0x24,
            MpRemap0 = 0x30,
            MpRemap1 = 0x34,
            MpRemap2 = 0x38,
            SP5RemapC = 0x40,
            MonSel8040 = 0x80,
            TestFeaturePeri0 = 0x90,
            TestResultPeri = 0x9C,
            TestFeatureLmac0 = 0xA0,
            TestResultLmac = 0xAC,
            ChEnDma = 0x100,
            SelUDmaKDma = 0x104,
            ChEnBreq = 0x108,
            ChEnSreq = 0x10C,
        }
    }
}
