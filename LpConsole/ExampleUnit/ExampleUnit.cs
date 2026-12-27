// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Tinyhand;

namespace LpConsole.Example;

/// <summary>
/// An example of a unit that extends Lp with a command, strings, and work at the start and the end of the program.
/// </summary>
public class ExampleUnit : UnitBase, IUnitPreparable, IUnitExecutable
{
    public static void SampleCode()
    {
        var builder = new Builder()
            .Configure(x => { }); // Custom configuration

        var unit = builder.Build();
    }

    public static void Configure(IUnitConfigurationContext context)
    {
        context.AddSingletonUnit<ExampleUnit>();
        context.AddSubcommand(typeof(ExampleSubcommand));
    }

    /// <summary>
    /// Builds <see cref="ExampleUnit"/> as a program of its own. It can also be added to the builder of another unit instead of calling <see cref="ExampleUnit.Configure(IUnitConfigurationContext)"/>.
    /// </summary>
    public class Builder : UnitBuilder<Product>
    {// Builder class for customizing dependencies.
        public Builder()
            : base()
        {// Configuration for TestClass.
            this.Configure(context => ExampleUnit.Configure(context));
        }
    }

    /// <summary>
    /// The product of <see cref="Builder"/>. A real unit adds its own behavior here.
    /// </summary>
    public class Product : UnitProduct
    {// Unit class for customizing behaviors.
        /** <summary>An example of a parameter object. It is not used.</summary> */
        public record Param();

        public Product(UnitContext context)
            : base(context)
        {
        }
    }

    #region FieldAndProperty

    private readonly ILogger logger;

    #endregion

    public ExampleUnit(UnitContext context, ILogger<ExampleUnit> logger)
        : base(context)
    {
        this.logger = logger;
    }

    async Task IUnitPreparable.PrepareAsync(UnitContext unitContext, CancellationToken cancellationToken)
    {
        // Load strings
        var asm = System.Reflection.Assembly.GetExecutingAssembly();
        try
        {
            HashedString.LoadAssembly(null, asm, "ExampleUnit.strings-en.tinyhand");
            // HashedString.LoadAssembly("ja", asm, "ExampleUnit.strings-ja.tinyhand");
        }
        catch
        {
        }

        this.logger.GetWriter()?.Write("Example unit prepared");
    }

    async Task IUnitExecutable.StartAsync(UnitContext unitContext, CancellationToken cancellationToken)
    {
        this.logger.GetWriter()?.Write("Example unit started");
    }

    async Task IUnitExecutable.StopAsync(UnitContext unitContext, CancellationToken cancellationToken)
    {
    }

    async Task IUnitExecutable.TerminateAsync(UnitContext unitContext, CancellationToken cancellationToken)
    {
        this.logger.GetWriter()?.Write("Example unit terminated");
    }
}
