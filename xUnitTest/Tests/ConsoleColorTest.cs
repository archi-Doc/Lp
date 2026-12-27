// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Arc.Threading;
using Arc.Unit;
using Lp;
using Lp.NetServices;
using Lp.Services;
using Netsphere;
using SimplePrompt;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

/// <summary>
/// Tests the colors of <see cref="ConsoleUserInterfaceService"/> and <see cref="RemoteUserInterfaceService"/>: they can be disabled, and the option <c>ColorConsole</c> applies before the unit starts.
/// </summary>
[Collection(LpFixtureCollection.Name)]
public sealed class ConsoleColorTest : IDisposable
{
    public void Dispose()
        => SimpleConsole.Instance.EnableColor = true; // Shared by the whole process.

    [Fact]
    public void TheServiceOfTheConsoleChangesTheConsole()
    {
        var service = new ConsoleUserInterfaceService(SimpleConsole.Instance);
        Assert.True(service.EnableColor);
        service.EnableColor = false;
        Assert.False(SimpleConsole.Instance.EnableColor);
        service.EnableColor = true;
        Assert.True(SimpleConsole.Instance.EnableColor);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheOptionAppliesBeforeTheUnitStarts(bool colorConsole)
    {// The first lines are written while the vault is loaded.
        SimpleConsole.Instance.EnableColor = !colorConsole;
        var directory = TestUnit.NewDataDirectory();
        var product = TestUnit.CreateBuilder(new() { DataDirectory = directory, ColorConsole = colorConsole, }).Build();
        Assert.Equal(colorConsole, SimpleConsole.Instance.EnableColor);

        var root = product.Context.ExecutionRoot;
        root.RequestTermination(TerminationOptions.IncludeIndependent);
        Assert.True(await root.WaitForTerminationAsync(TimeSpan.FromSeconds(10), TerminationOptions.IncludeIndependent, TestContext.Current.CancellationToken));
        Directory.Delete(directory, true);
    }

    [Fact]
    public void TheRemoteServiceSendsNoColorIfColorsAreDisabled()
    {
        var receiver = new ColorReceiver();
        var service = new RemoteUserInterfaceService(receiver);
        WriteAll();
        Assert.Equal([ConsoleColor.Red, ConsoleColor.Red, ConsoleColor.Red, ConsoleColor.Red, LogLevel.Error], receiver.Colors);

        receiver.Colors.Clear();
        service.EnableColor = false;
        WriteAll();
        Assert.Equal(Enumerable.Repeat<object>(ConsoleHelper.DefaultColor, 5), receiver.Colors);

        void WriteAll()
        {
            service.Write("a", ConsoleColor.Red);
            service.Write("a".AsSpan(), ConsoleColor.Red);
            service.WriteLine("a", ConsoleColor.Red);
            service.WriteLine("a".AsSpan(), ConsoleColor.Red);
            service.WriteLine(LogLevel.Error, "a");
        }
    }

    private sealed class ColorReceiver : IRemoteUserInterfaceReceiver
    {
        /// <summary>
        /// Gets the color or the log level of each received text.
        /// </summary>
        public List<object> Colors { get; } = [];

        public IUserInterfaceService UserInterfaceService { get; set; } = new ScriptedUserInterfaceService();

        public string OutputPrefix { get; set; } = string.Empty;

        public string InputPrefix { get; set; } = string.Empty;

        public int Id { get; set; }

        public Task Write(string? message, ConsoleColor color)
            => this.Add(color);

        public Task WriteLine(int lineNumber, string? message, ConsoleColor color)
            => this.Add(color);

        public Task WriteLine(int lineNumber, LogLevel logLevel, string? message)
            => this.Add(logLevel);

        public Task<NetResultAndValue<RemoteInputResult>> ReadLine(CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<NetResultAndValue<RemoteInputResult>> ReadLine(bool cancelOnEscape, string? description, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<NetResultAndValue<RemoteInputResult>> ReadPassword(bool cancelOnEscape, string? description, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<NetResultAndValue<RemoteInputResult>> ReadYesNo(bool cancelOnEscape, string? description, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task ReturnInputControl(int id)
            => Task.CompletedTask;

        private Task Add(object value)
        {
            this.Colors.Add(value);
            return Task.CompletedTask;
        }
    }
}
