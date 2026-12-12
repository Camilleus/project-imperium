using System.IO;
using Imperium.Headless;

namespace Imperium.Host.Tests.Headless;

public class HeadlessRunnerTests
{
    private static (int Code, string Out, string Err) Run(params string[] args)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        int code = HeadlessRunner.Run(args, output, error);
        return (code, output.ToString().Replace("\r\n", "\n"), error.ToString());
    }

    [Fact]
    public void Run_InitializesExecutesACommandAndReportsTheResult()
    {
        (int code, string output, string err) = Run("run", "--seed", "42", "--ticks", "60", "--set-tax", "10:1:2500");
        Assert.Equal(0, code);
        Assert.Equal("", err);
        Assert.Contains("tick=10 submit request=1 set-tax country=1 bp=2500\n", output);
        Assert.Contains("tick=10 result request=1 accepted\n", output);
        Assert.Contains("date=1-03-01 tick=60\n", output);
        Assert.Contains("country 1 Country 1 controller=player1 tax_bp=2500 ", output);
        Assert.Contains("country 2 Country 2 controller=ai tax_bp=1000 ", output);
    }

    [Fact]
    public void Run_ReportsRejectionReasons()
    {
        (_, string output, _) = Run("run", "--ticks", "5", "--set-tax", "0:2:100", "--set-tax", "1:1:9999");
        Assert.Contains("rejected:NotController", output);
        Assert.Contains("rejected:OutOfRange", output);
    }

    [Fact]
    public void Run_IsDeterministic()
    {
        string[] args = { "run", "--seed", "7", "--ticks", "400", "--set-tax", "30:1:3500" };
        Assert.Equal(Run(args).Out, Run(args).Out);
        Assert.NotEqual(Run(args).Out, Run("run", "--seed", "8", "--ticks", "400", "--set-tax", "30:1:3500").Out);
    }

    [Theory]
    [InlineData("")]
    [InlineData("go")]
    public void Run_RequiresTheRunVerb(string verb)
    {
        (int code, _, string err) = verb.Length == 0 ? Run() : Run(verb);
        Assert.Equal(2, code);
        Assert.Contains("usage", err);
    }

    [Theory]
    [InlineData("--seed")]
    [InlineData("--ticks", "x")]
    [InlineData("--ticks", "-1")]
    [InlineData("--countries", "0")]
    [InlineData("--set-tax", "1:2")]
    [InlineData("--bogus", "1")]
    public void Run_RejectsBadArguments(params string[] bad)
    {
        string[] args = new string[bad.Length + 1];
        args[0] = "run";
        bad.CopyTo(args, 1);
        (int code, string output, string err) = Run(args);
        Assert.Equal(2, code);
        Assert.Equal("", output);
        Assert.NotEqual("", err);
    }
}
