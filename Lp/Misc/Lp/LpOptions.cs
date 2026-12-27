// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Arc.Crypto;
using Lp.Services;
using SimpleCommandLine;

namespace Lp.Data;

/// <summary>
/// The options of Lp. They come from the file of <see cref="OptionsPath"/> and the arguments, which take precedence. Some are also read from environment variables.
/// </summary>
[TinyhandObject(ImplicitMemberNameAsKey = true)]
public partial record LpOptions
{
    public const string DefaultOptionsName = "Options.tinyhand";
    internal const string CertificateRelayPublicKeyName = "CertificateRelayPublickey";

    [SimpleOption("LoadOptions", Description = "Options path")]
    public string OptionsPath { get; init; } = string.Empty;

    [SimpleOption("VaultPass", Description = "Passphrase for vault", ReadFromEnvironment = true)]
    public string? VaultPass { get; set; } = null;

    [SimpleOption("Port", Description = "Port number associated with the address", ReadFromEnvironment = true)]
    public int Port { get; set; }

    [SimpleOption("Test", Description = "Enable test features")]
    public bool TestFeatures { get; set; } = false;

    [SimpleOption("DataDirectory", Description = "Data directory", ReadFromEnvironment = true)]
    public string DataDirectory { get; init; } = string.Empty;

    [SimpleOption("VaultPath", Description = "Vault path")]
    public string VaultPath { get; init; } = string.Empty;

    // [SimpleOption("remotekey", Description = "Base64 representation of remote public key")]
    // public string RemotePublicKeyBase64 { get; init; } = string.Empty;

    [SimpleOption("Domain", Description = "Domain assignment", ReadFromEnvironment = true)]
    public string Domain { get; init; } = string.Empty;

    [SimpleOption("NodeName", Description = "Node name", ReadFromEnvironment = true)]
    public string NodeName { get; init; } = string.Empty;

    [SimpleOption("NodeList", Description = "Node list", ReadFromEnvironment = true)]
    public string NodeList { get; init; } = string.Empty;

    [SimpleOption("Lifespan", Description = "Time in seconds until the application automatically shuts down.")]
    public long Lifespan { get; init; }

    [SimpleOption("ConfirmExit", Description = "Confirms application exit")]
    public bool ConfirmExit { get; init; } = false;

    [SimpleOption("ColorConsole", Description = "Enable color console")]
    public bool ColorConsole { get; init; } = true;

    [SimpleOption("Ping", Description = "Enable ping function")]
    public bool EnablePing { get; set; } = true;

    [SimpleOption("Server", Description = "Enable server function")]
    public bool EnableServer { get; set; } = false;

    [SimpleOption("Alternative", Description = "Enable alternative (debug) terminal")]
    public bool EnableAlternative { get; set; } = false;

    [SimpleOption(NetConstants.NodeSecretKeyName, Description = "Node secret key", ReadFromEnvironment = true)]
    public string NodeSecretKey { get; set; } = string.Empty;

    [SimpleOption(NetConstants.RemotePublicKeyName, Description = "Remote public key", ReadFromEnvironment = true)]
    public string RemotePublicKey { get; set; } = string.Empty;

    [SimpleOption(CertificateRelayPublicKeyName, Description = "Public key for CertificateRelayControl", ReadFromEnvironment = true)]
    public string CertificateRelayPublicKey { get; set; } = string.Empty;

    [SimpleOption("MasterKey", Description = "Master key for merger and linker", ReadFromEnvironment = true)]
    public string MasterKey { get; set; } = string.Empty;

    [SimpleOption("CreditPeer", Description = "Specify the Credit peer in the CodeAndCredit format (Code@Credit)", ReadFromEnvironment = true)]
    public string CreditPeer { get; set; } = string.Empty;

    [SimpleOption("RelayPeerPrivault", Description = "Private key or vault name for Relay peer", ReadFromEnvironment = true)]
    public string RelayPeerPrivault { get; set; } = "RelayPeer";

    [SimpleOption("ContentPeerPrivault", Description = "Private key or vault name for Content peer", ReadFromEnvironment = true)]
    public string ContentPeerPrivault { get; set; } = "ContentPeer";

    [SimpleOption("MergerCode", Description = "Private key or authority/vault name for Merger", ReadFromEnvironment = true)]
    public string MergerCode { get; set; } = string.Empty;

    [SimpleOption("RelayMergerCode", Description = "Private key or authority/vault name for Relay merger", ReadFromEnvironment = true)]
    public string RelayMergerCode { get; set; } = string.Empty;

    [SimpleOption("LinkerCode", Description = "Private key or authority/vault name for Linker", ReadFromEnvironment = true)]
    public string LinkerCode { get; set; } = string.Empty;

    public NetOptions ToNetOptions()
    {
        this.PrepareMasterKey();

        return new NetOptions() with
        {
            Port = this.Port,
            NodeName = this.NodeName,
            NodeSecretKey = this.NodeSecretKey,
            NodeList = this.NodeList,
            EnablePing = this.EnablePing,
            EnableServer = this.EnableServer,
            EnableAlternative = this.EnableAlternative,
        };
    }

    /// <summary>
    /// Derives the codes that are not specified (node, merger, relay merger and linker) from <see cref="MasterKey"/>.
    /// </summary>
    /// <returns><see langword="false"/> if the master key is specified but invalid; otherwise, <see langword="true"/>.</returns>
    internal bool PrepareMasterKey()
    {
        var key = this.MasterKey;
        if (!string.IsNullOrEmpty(key))
        {
            if (!Lp.Services.MasterKey.TryParseWhole(key, out var masterKey))
            {
                // this.logger?.GetWriter(LogLevel.Error)?.Write(Hashed.Error.InvalidMasterKey);
                return false;
            }

            if (string.IsNullOrEmpty(this.NodeSecretKey))
            {
                (_, var seedKey) = masterKey.CreateSeedKey(Lp.Services.MasterKey.Kind.Node);
                this.NodeSecretKey = seedKey.UnsafeToString();
            }

            if (string.IsNullOrEmpty(this.MergerCode))
            {
                (_, var seedKey) = masterKey.CreateSeedKey(Lp.Services.MasterKey.Kind.Merger);
                this.MergerCode = seedKey.UnsafeToString();
            }

            if (string.IsNullOrEmpty(this.RelayMergerCode))
            {
                (_, var seedKey) = masterKey.CreateSeedKey(Lp.Services.MasterKey.Kind.RelayMerger);
                this.RelayMergerCode = seedKey.UnsafeToString();
            }

            if (string.IsNullOrEmpty(this.LinkerCode))
            {
                (_, var seedKey) = masterKey.CreateSeedKey(Lp.Services.MasterKey.Kind.Linker);
                this.LinkerCode = seedKey.UnsafeToString();
            }
        }

        return true;
    }
}
