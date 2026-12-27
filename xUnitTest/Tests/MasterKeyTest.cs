// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Arc;
using Arc.Crypto;
using Lp;
using Lp.Data;
using Lp.Services;
using Netsphere.Crypto;
using Xunit;

namespace xUnitTest;

/// <summary>
/// Tests <see cref="MasterKey"/>: its text, the key and the seedphrase of each <see cref="MasterKey.Kind"/>, and the option <see cref="LpOptions.MasterKey"/>.
/// </summary>
public class MasterKeyTest
{
    [Fact]
    public void FormattingAndParsingRespectBufferBoundaries()
    {
        var original = MasterKey.New();
        var text = original.ConvertToString();
        Assert.True(MasterKey.TryParse(text, out var parsed, out var read));
        Assert.Equal(text.Length, read);
        Assert.Equal(text, parsed.ConvertToString());
        Assert.False(original.TryFormat(new char[text.Length - 1], out var written));
        Assert.Equal(0, written);
        Assert.False(MasterKey.TryParse(text.AsSpan(1), out _, out read));
        Assert.Equal(0, read);
        Assert.False(MasterKey.TryParse(new string('!', text.Length), out _, out read));
        Assert.Equal(0, read);
    }

    [Fact]
    public void ConcurrentDerivationIsDeterministicAndDoesNotModifyMasterKey()
    {
        var encoded = FastBase64Url.EncodeToString(Enumerable.Range(0, MasterKey.Size).Select(x => (byte)x).ToArray());
        Assert.True(MasterKey.TryParse(encoded, out var master, out _));
        var kinds = Enum.GetValues<MasterKey.Kind>();
        var expected = kinds.Select(kind => master.CreateSeedKey(kind).Seedphrase).ToArray();
        Parallel.For(0, 512, i =>
        {
            var index = i % kinds.Length;
            Assert.Equal(expected[index], master.CreateSeedKey(kinds[index]).Seedphrase);
            Assert.Equal(encoded, master.ConvertToString());
        });
        Assert.Equal(kinds.Length, expected.Distinct().Count());
    }

    [Fact]
    public void TheSeedphraseRestoresTheKey()
    {
        var masterKey = MasterKey.New();
        foreach (var kind in Enum.GetValues<MasterKey.Kind>())
        {
            (var seedphrase, var seedKey) = masterKey.CreateSeedKey(kind);
            var orientation = kind == MasterKey.Kind.Node ? KeyOrientation.Encryption : KeyOrientation.Signature;
            Assert.Equal(SeedKey.New(Seedphrase.TryGetSeed(seedphrase)!, orientation).UnsafeToString(), seedKey.UnsafeToString());
        }
    }

    [Theory]
    [InlineData("{0}", true)]
    [InlineData("{0}==", true)] // The padding of Base64
    [InlineData(" {0}\r\n", true)]
    [InlineData("{0}A", false)]
    [InlineData("{0}AAAA!?", false)]
    [InlineData("{0}{0}", false)]
    [InlineData("A{0}", false)] // Its first characters are a master key too.
    public void TheOptionMustBeAMasterKeyAsAWhole(string format, bool isValid)
    {
        var text = FastBase64Url.EncodeToString([.. Enumerable.Range(1, MasterKey.Size - 1).Select(x => (byte)x), 0]);
        Assert.True(MasterKey.TryParse(text, out var masterKey, out _));
        Assert.True(MasterKey.TryParse($"A{text}", out _, out _)); // The last byte is 0, so the text can also be read if a character is inserted.

        var options = new LpOptions() { MasterKey = string.Format(format, text), };
        var netOptions = options.ToNetOptions();
        Assert.Equal(isValid ? masterKey.CreateSeedKey(MasterKey.Kind.Node).SeedKey.UnsafeToString() : string.Empty, netOptions.NodeSecretKey);
        Assert.Equal(isValid ? masterKey.CreateSeedKey(MasterKey.Kind.Merger).SeedKey.UnsafeToString() : string.Empty, options.MergerCode);
        Assert.Equal(isValid, options.RelayMergerCode.Length > 0);
        Assert.Equal(isValid, options.LinkerCode.Length > 0);
    }
}
