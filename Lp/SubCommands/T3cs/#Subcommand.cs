// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

namespace Lp.Subcommands.T3cs;

/// <summary>
/// Registers the commands for credits and proofs.
/// </summary>
public static class Subcommand
{
    public static void Configure(IUnitConfigurationContext context)
    {
        context.AddSubcommand(typeof(IdentifyCreditSubcommand));
        context.AddSubcommand(typeof(InspectOwnerSubcommand));
        context.AddSubcommand(typeof(SignEvolProofSubcommand));
        context.AddSubcommand(typeof(NewCertificateProofSubcommand));
    }
}
