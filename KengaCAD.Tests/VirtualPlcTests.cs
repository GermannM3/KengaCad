using Xunit;

namespace KengaCAD.Tests;

/// <summary>
/// Тесты виртуального ПЛК: дискретные входы-выходы и регистры.
/// </summary>
public class VirtualPlcTests
{
    [Fact]
    public void SetAndGetDiscreteOutput()
    {
        var plc = new VirtualPlc();
        plc.SetOutput("DO1", true);
        Assert.True(plc.GetOutput("DO1"));

        plc.SetOutput("DO1", false);
        Assert.False(plc.GetOutput("DO1"));
    }

    [Fact]
    public void SetAndGetDiscreteInput()
    {
        var plc = new VirtualPlc();
        plc.SetInput("DI1", true);
        Assert.True(plc.GetInput("DI1"));

        plc.SetInput("DI1", false);
        Assert.False(plc.GetInput("DI1"));
    }

    [Fact]
    public void SetAndGetRegister()
    {
        var plc = new VirtualPlc();
        plc.SetRegister("R1", 1234);
        Assert.Equal(1234, plc.GetRegister("R1"));

        plc.SetRegister("R1", 0);
        Assert.Equal(0, plc.GetRegister("R1"));
    }

    [Fact]
    public void UnreadOutputReturnsFalse()
    {
        var plc = new VirtualPlc();
        Assert.False(plc.GetOutput("NEVER_SET"));
    }

    [Fact]
    public void UnreadInputReturnsFalse()
    {
        var plc = new VirtualPlc();
        Assert.False(plc.GetInput("NEVER_SET"));
    }

    [Fact]
    public void UnreadRegisterReturnsZero()
    {
        var plc = new VirtualPlc();
        Assert.Equal(0, plc.GetRegister("NEVER_SET"));
    }

    [Fact]
    public void RegisterRangeValidation()
    {
        var plc = new VirtualPlc();
        Assert.Throws<ArgumentOutOfRangeException>(() => plc.SetRegister("R1", -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => plc.SetRegister("R1", 65536));
    }

    [Fact]
    public void EmptyNameThrows()
    {
        var plc = new VirtualPlc();
        Assert.Throws<ArgumentException>(() => plc.SetOutput("", true));
        Assert.Throws<ArgumentException>(() => plc.SetInput("", true));
        Assert.Throws<ArgumentException>(() => plc.SetRegister("", 100));
    }

    [Fact]
    public void ClearResetsAllStates()
    {
        var plc = new VirtualPlc();
        plc.SetOutput("DO1", true);
        plc.SetInput("DI1", true);
        plc.SetRegister("R1", 999);

        plc.Clear();

        Assert.False(plc.GetOutput("DO1"));
        Assert.False(plc.GetInput("DI1"));
        Assert.Equal(0, plc.GetRegister("R1"));
    }

    [Fact]
    public void EnumerateNames()
    {
        var plc = new VirtualPlc();
        plc.SetOutput("DO1", true);
        plc.SetOutput("DO2", false);
        plc.SetInput("DI1", true);
        plc.SetRegister("R1", 100);

        Assert.Contains("DO1", plc.OutputNames);
        Assert.Contains("DO2", plc.OutputNames);
        Assert.Contains("DI1", plc.InputNames);
        Assert.Contains("R1", plc.RegisterNames);
    }
}