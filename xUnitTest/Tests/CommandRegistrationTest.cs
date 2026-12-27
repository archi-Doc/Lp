// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Reflection;
using Lp;
using Microsoft.Extensions.DependencyInjection;
using SimpleCommandLine;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

/// <summary>
/// Tests the registration of the commands in <see cref="LpUnit"/>: the service provider can create each one.
/// </summary>
[Collection(LpFixtureCollection.Name)]
public class CommandRegistrationTest : IClassFixture<LpFixture>
{
    private readonly IServiceProvider serviceProvider;

    public CommandRegistrationTest(LpFixture fixture)
    {
        this.serviceProvider = fixture.ServiceProvider;
    }

    [Fact]
    public void EveryRegisteredCommandCanBeCreated()
    {// A service that is missing for the constructor of a command is not noticed until the command is executed.
        using var scope = this.serviceProvider.CreateScope();
        var isService = scope.ServiceProvider.GetRequiredService<IServiceProviderIsService>();
        var types = typeof(LpUnit).Assembly.GetTypes().Where(x => x.IsDefined(typeof(SimpleCommandAttribute)) && isService.IsService(x)).ToArray();
        Assert.True(types.Length > 50, $"{types.Length} commands"); // Including the commands of the nested groups
        Assert.All(types, x => Assert.NotNull(scope.ServiceProvider.GetRequiredService(x)));
    }
}
