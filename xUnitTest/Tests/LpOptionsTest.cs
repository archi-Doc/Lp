// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Reflection;
using Arc.Threading;
using Lp;
using Lp.Data;
using Microsoft.Extensions.DependencyInjection;
using SimpleCommandLine;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

/// <summary>
/// Tests how <see cref="LpOptions"/> is read from the command line, the option file and the environment variables: an invalid value is ignored and reported without secrets, and an argument keeps its special characters.
/// </summary>
[Collection(LpFixtureCollection.Name)]
public sealed class LpOptionsTest : IDisposable
{// Builds the unit in the same way as the application: from the command line.
    private readonly string dataDirectory = TestUnit.NewDataDirectory();
    private readonly Dictionary<string, string?> environmentVariables = new(); // Of the developer

    public LpOptionsTest()
    {// The omitted options are read from the environment variables.
        foreach (var x in typeof(LpOptions).GetProperties())
        {
            if (x.GetCustomAttribute<SimpleOptionAttribute>() is { ReadFromEnvironment: true } option)
            {
                this.environmentVariables.Add(option.LongName, Environment.GetEnvironmentVariable(option.LongName));
                Environment.SetEnvironmentVariable(option.LongName, null);
            }
        }
    }

    public void Dispose()
    {
        foreach (var x in this.environmentVariables)
        {
            Environment.SetEnvironmentVariable(x.Key, x.Value);
        }

        Directory.Delete(this.dataDirectory, true);
    }

    [Theory]
    [InlineData("-Port 5000o", "(-Port 5000o)")]
    [InlineData("-Lifespan 1h", "(-Lifespan 1h)")]
    [InlineData("-Server yes", "(-Server yes)")]
    [InlineData("-LoadOptions", "'LoadOptions'")]
    public async Task AnInvalidValueIsReportedAndIgnored(string args, string expected)
    {
        const string Password = "p@ss-5f1c";
        var (options, output) = await this.Build($"-VaultPass {Password} {args}");
        Assert.Contains(expected, output);
        Assert.DoesNotContain(Password, output);
        Assert.Equal(Password, options.VaultPass);
        Assert.Equal((0, 0, false, string.Empty), (options.Port, options.Lifespan, options.EnableServer, options.OptionsPath));
    }

    [Fact]
    public async Task AnInvalidEnvironmentVariableIsReportedWithoutItsValue()
    {
        Environment.SetEnvironmentVariable("Port", "5000o"); // Dispose() restores it.
        var (options, output) = await this.Build(string.Empty);
        Assert.Contains("option 'Port'", output);
        Assert.DoesNotContain("5000o", output);
        Assert.Equal(0, options.Port);
    }

    [Fact]
    public async Task OtherArgumentsAreAccepted()
    {// They may belong to another unit.
        var (options, output) = await this.Build("-Port 5000 -Unknown x value");
        Assert.Equal(5000, options.Port);
        Assert.DoesNotContain("Unknown", output);
        Assert.DoesNotContain("-Port", output); // The list of the options
    }

    [Theory]
    [InlineData("a:1,b:2")]
    [InlineData("p|w")]
    [InlineData("|")]
    [InlineData("it's")]
    [InlineData("'a b'")]
    [InlineData("'ab'")]
    [InlineData("ab{c")]
    [InlineData("a}b")]
    [InlineData("{-Port 1}")]
    [InlineData("a b")]
    [InlineData(" a ")]
    [InlineData("a\"b")]
    [InlineData("\"a b\"")]
    [InlineData("\"\"\"a\"\"\"")]
    [InlineData("a\"")]
    [InlineData("\"")]
    [InlineData("a\\\"b")]
    [InlineData("a\\'b")]
    [InlineData("\\\\'")]
    [InlineData("C:\\Temp\\")]
    [InlineData("C:\\My data\\")]
    [InlineData("\"a\" \\")]
    [InlineData("-a b")]
    [InlineData("-5p|w")]
    [InlineData("-5,3")]
    [InlineData("-.5{")]
    [InlineData("")]
    public async Task AnElementOfTheArgumentsIsOneValue(string value)
    {
        var args = new[] { "-NodeList", value, "-VaultPass", value, "-Port", "5000", };
        var (options, _) = await this.Build(LpUnit.Builder.JoinArguments(args) + " -Lifespan 5"); // "lpargs" is appended.
        Assert.Equal((value, value, 5000, 5), (options.NodeList, options.VaultPass, options.Port, options.Lifespan));
    }

    [Theory]
    [InlineData("\"-a\"", "-a")]
    [InlineData("\"\"\"-a\"\"\"", "-a")]
    [InlineData("\"a\\\"b\"", "a\"b")]
    [InlineData("'a b'", "a b")]
    public async Task ACommandLineKeepsItsRules(string text, string expected)
    {// The string of "lpargs"
        var (options, _) = await this.Build($"-NodeName {text} -Port 5000");
        Assert.Equal((expected, 5000), (options.NodeName, options.Port));
    }

    [Fact]
    public async Task TheCommandLineReplacesOnlyItsOptionsOfTheOptionFile()
    {
        Directory.CreateDirectory(this.dataDirectory);
        var path = Path.Combine(this.dataDirectory, "options.tinyhand");
        await File.WriteAllTextAsync(path, "Port = 5000, NodeName = \"File\", ConfirmExit = true", TestContext.Current.CancellationToken);

        var (options, _) = await this.Build($"-LoadOptions \"{path}\" -Port 6000");
        Assert.Equal((6000, "File", true, path), (options.Port, options.NodeName, options.ConfirmExit, options.OptionsPath));
    }

    private async Task<(LpOptions Options, string Output)> Build(string args)
    {
        var writer = new StringWriter();
        var output = Console.Out;
        Console.SetOut(writer);
        LpUnit.Product product;
        try
        {
            product = new LpUnit.Builder().Build($"-DataDirectory \"{this.dataDirectory}\" {args}");
        }
        finally
        {
            Console.SetOut(output);
        }

        var root = product.Context.ExecutionRoot;
        root.RequestTermination(TerminationOptions.IncludeIndependent);
        Assert.True(await root.WaitForTerminationAsync(TimeSpan.FromSeconds(10), TerminationOptions.IncludeIndependent, TestContext.Current.CancellationToken));

        var options = product.Context.ServiceProvider.GetRequiredService<LpOptions>();
        Assert.Equal(this.dataDirectory, options.DataDirectory);
        return (options, writer.ToString());
    }
}
