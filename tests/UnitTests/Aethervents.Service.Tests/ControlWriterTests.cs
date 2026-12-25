using Aethervents.Service;
using LibreHardwareMonitor.Hardware;

namespace Aethervents.Service.Tests;

/// <summary>H13: al encender el PC se perdía la primera orden y el ventilador se quedaba con la velocidad de la BIOS.</summary>
public sealed class ControlWriterTests
{
    /// <summary>Como el de LibreHardwareMonitor: solo escribe en el chip si cambia el modo o el valor.</summary>
    private sealed class FakeControl : IControl
    {
        public ControlMode ControlMode { get; private set; } = ControlMode.Undefined;
        public Identifier Identifier => new("control", "0");
        public float MaxSoftwareValue => 100;
        public float MinSoftwareValue => 0;
        public ISensor Sensor => null!;
        public float SoftwareValue { get; private set; }

        /// <summary>El chip está ocupado: la orden se pierde sin avisar.</summary>
        public bool Busy { get; set; }
        public float Chip { get; set; } = 60;
        public int Writes { get; private set; }
        public int Defaults { get; private set; }

        public void SetSoftware(float value)
        {
            if (ControlMode != ControlMode.Software)
            {
                ControlMode = ControlMode.Software;
                Write();
            }
            if (SoftwareValue != value)
            {
                SoftwareValue = value;
                Write();
            }
        }

        public void SetDefault()
        {
            ControlMode = ControlMode.Default;
            Defaults++;
        }

        private void Write()
        {
            if (Busy)
                return;
            Writes++;
            Chip = SoftwareValue;
        }
    }

    private DateTimeOffset _now = new(2026, 12, 25, 9, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(24)]
    [InlineData(100)]
    public void AnOrderLostAtStartIsWrittenAgain(float duty)
    {
        var control = new FakeControl { Busy = true };
        var writer = new ControlWriter(control, () => _now);
        writer.Set(duty);
        Assert.Equal(60, control.Chip);

        control.Busy = false;
        for (int i = 0; i < 6; i++)
        {
            _now = _now.AddSeconds(1);
            writer.Set(duty);
        }

        Assert.Equal(duty, control.Chip);
        // Sin pasar por la BIOS mientras tanto.
        Assert.Equal(0, control.Defaults);
    }

    [Fact]
    public void AChipThatNeverReachesTheValueIsNotWrittenEverySecond()
    {
        var control = new FakeControl();
        var writer = new ControlWriter(control, () => _now);
        for (int i = 0; i < 30; i++)
        {
            writer.Set(20);
            _now = _now.AddSeconds(1);
        }
        Assert.InRange(control.Writes, 4, 16);
    }

    [Fact]
    public void ANewValueIsWrittenAtOnce()
    {
        var control = new FakeControl();
        var writer = new ControlWriter(control, () => _now);
        writer.Set(24);
        writer.Set(50);
        Assert.Equal(50, control.Chip);
    }
}
