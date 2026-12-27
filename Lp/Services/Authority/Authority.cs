// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Collections.Concurrent;
using Lp.T3cs;
using Netsphere.Crypto;
using Tinyhand.IO;

namespace Lp.Services;

/// <summary>
/// A secret seed from which the keys of an owner are derived: one key for the authority itself, and a different key for each credit.<br/>
/// It is stored in a vault with its own password. With <see cref="AuthorityLifecycle.Duration"/>, the password has to be entered again when the duration has elapsed.
/// </summary>
[TinyhandObject]
public sealed partial class Authority
{
    public const string Name = "Authority";
    private const int MinimumSeedLength = 32;

    #region FieldAndProperty

    [Key(0)]
    private byte[] seed = Array.Empty<byte>();

    [Key(1)]
    public AuthorityLifecycle Lifecycle { get; private set; }

    [Key(2)]
    public long DurationMics { get; private set; }

    [IgnoreMember]
    public Vault? Vault { get; internal set; }

    [IgnoreMember]
    public long ExpirationMics { get; private set; }

    [IgnoreMember]
    private ConcurrentDictionary<Credit, SeedKey> seedKeyCache = new();

    #endregion

    public Authority(byte[]? seed, AuthorityLifecycle lifecycle, long durationMics)
    {
        if (seed == null || seed.Length < MinimumSeedLength)
        {
            this.seed = new byte[MinimumSeedLength];
            RandomVault.Default.NextBytes(this.seed);
        }
        else
        {
            this.seed = seed;
        }

        this.Lifecycle = lifecycle;
        this.DurationMics = durationMics;
    }

    internal Authority()
    {
    }

    public void ResetExpirationMics()
    {
        if (this.Lifecycle == AuthorityLifecycle.Duration)
        {
            this.ExpirationMics = Mics.FastUtcNow + this.DurationMics;
        }
    }

    public bool IsExpired
    {
        get
        {
            if (this.Lifecycle == AuthorityLifecycle.Duration)
            {
                return this.ExpirationMics < Mics.FastUtcNow;
            }
            else
            {
                return false;
            }
        }
    }

    public SeedKey GetSeedKey()
        => this.seedKeyCache.GetOrAdd(Credit.Default, static (x, seed) => SeedKey.NewSignature(seed), this.seed);

    public SeedKey GetSeedKey(Credit credit)
        => this.seedKeyCache.GetOrAdd(credit, static (x, seed) => CreateSeedKey(seed, x), this.seed);

    public EncryptionPublicKey GetEncryptionPublicKey()
        => this.GetSeedKey().GetEncryptionPublicKey();

    public EncryptionPublicKey GetEncryptionPublicKey(Credit credit)
        => this.GetSeedKey(credit).GetEncryptionPublicKey();

    public SignaturePublicKey GetSignaturePublicKey()
        => this.GetSeedKey().GetSignaturePublicKey();

    public SignaturePublicKey GetSignaturePublicKey(Credit credit)
        => this.GetSeedKey(credit).GetSignaturePublicKey();

    public override int GetHashCode()
        => this.seed.Length >= sizeof(int) ? BitConverter.ToInt32(this.seed.AsSpan()) : this.seed.Length;

    public override string ToString()
        => $"PublicKey=\"{this.GetSeedKey().GetSignaturePublicKey()}\", Lifetime={this.Lifecycle}, DurationMics={this.DurationMics}";

    internal static Authority? GetFromVault(Vault vault)
    {
        if (vault.TryGetObject<Authority>(Name, out var authority, out _))
        {
            authority.Vault = vault;
            return authority;
        }
        else
        {
            // vault.ParentVault?.Remove(name);
            return default;
        }
    }

    private static SeedKey CreateSeedKey(byte[] seed, Credit credit)
    {
        SeedKey seedKey;
        var writer = TinyhandWriter.CreateFromThreadStaticBuffer();
        try
        {
            writer.WriteRaw(seed);
            TinyhandSerializer.SerializeObject(ref writer, credit);
            writer.FlushAndGetReadOnlySpan(out var span, out _);

            Span<byte> s = stackalloc byte[Blake3.HashLength];
            Blake3.Get256Span(span, s);
            seedKey = SeedKey.New(s, KeyOrientation.NotSpecified);
        }
        finally
        {
            writer.Dispose();
        }

        return seedKey;
    }
}
