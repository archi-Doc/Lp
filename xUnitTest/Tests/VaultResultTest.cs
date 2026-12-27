// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Arc.Crypto;
using Lp.Services;
using Microsoft.Extensions.DependencyInjection;
using Netsphere.Crypto;
using Tinyhand;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

/// <summary>
/// Tests <see cref="Vault"/>: the <see cref="VaultResult"/> of each operation, child vaults, and which changes are saved.
/// </summary>
[Collection(LpFixtureCollection.Name)]
public class VaultResultTest : IClassFixture<LpFixture>
{
    private readonly Vault root;
    private readonly string prefix = Guid.NewGuid().ToString("N") + "\\";

    public VaultResultTest(LpFixture fixture)
    {
        this.root = fixture.ServiceProvider.GetRequiredService<VaultControl>().Root;
    }

    [Fact]
    public void UndeserializableContentIsReportedAsAFailureNotASuccess()
    {
        var name = this.prefix + "broken";
        this.root.AddByteArray(name, [0xC1]); // Never a valid MessagePack value.

        Assert.False(this.root.TryGet<VaultTestRecord>(name, out var value, out var result));
        Assert.Null(value);
        Assert.Equal(VaultResult.DeserializationFailure, result);
    }

    [Fact]
    public void ADamagedItemIsReportedAndKept()
    {
        PasswordEncryption.Encrypt([0xC1], "pass", out var damagedVault);
        var vault = Load(new()
        {
            { "object", new(1, [0xC1]) },
            { "vault", new(2, damagedVault) },
            { "objectWithoutData", new(1, null) },
            { "vaultWithoutData", new(2, null) },
        });

        Assert.False(vault.TryGetObject<ThrowingVaultObject>("object", out _, out var result));
        Assert.Equal(VaultResult.DeserializationFailure, result);
        Assert.False(vault.TryGetVault("vault", "pass", out var child, out result));
        Assert.Null(child);
        Assert.Equal(VaultResult.DeserializationFailure, result);
        Assert.False(vault.TryGetObject<ThrowingVaultObject>("objectWithoutData", out _, out result));
        Assert.Equal(VaultResult.DeserializationFailure, result);
        Assert.False(vault.TryGetVault("vaultWithoutData", "pass", out _, out result));
        Assert.Equal(VaultResult.NotFound, result);

        // A later version may be able to read the damaged data. The other items hold nothing.
        var items = TinyhandSerializer.Deserialize<VaultFormat>(TinyhandSerializer.Serialize(vault))!.Items;
        Assert.Equal(["object", "vault"], items.Keys.Order());
        Assert.Equal([0xC1], items["object"].Data);
        Assert.Equal(damagedVault, items["vault"].Data);
        Assert.True(vault.ModifiedFlag); // The removal is saved.

        static Vault Load(Dictionary<string, VaultFormatItem> items)
            => TinyhandSerializer.Deserialize<Vault>(TinyhandSerializer.Serialize(new VaultFormat(items)))!;
    }

    [Fact]
    public void ARoundTrippedValueIsReportedAsASuccess()
    {
        var name = this.prefix + "record";
        var record = new VaultTestRecord(7, "seven");
        Assert.True(this.root.TryAdd(name, record, out var addResult));
        Assert.Equal(VaultResult.Success, addResult);
        Assert.False(this.root.TryAdd(name, record, out addResult));
        Assert.Equal(VaultResult.AlreadyExists, addResult);

        Assert.True(this.root.TryGet<VaultTestRecord>(name, out var value, out var result));
        Assert.Equal(VaultResult.Success, result);
        Assert.Equal(record, value);
    }

    [Fact]
    public void MissingNamesAreReportedAsNotFound()
    {
        var name = this.prefix + "missing";
        Assert.False(this.root.TryGet<VaultTestRecord>(name, out _, out var result));
        Assert.Equal(VaultResult.NotFound, result);
        Assert.False(this.root.TryGetByteArray(name, out _, out result));
        Assert.Equal(VaultResult.NotFound, result);
        Assert.False(this.root.TryGetObject<VaultTestRecord>(name, out _, out result));
        Assert.Equal(VaultResult.NotFound, result);
        Assert.False(this.root.TryGetVault(name, null, out _, out result));
        Assert.Equal(VaultResult.NotFound, result);
        Assert.False(this.root.Contains(name));
        Assert.False(this.root.Remove(name));
    }

    [Fact]
    public void NamesArePrefixFilteredAndRemovable()
    {
        this.root.AddByteArray(this.prefix + "a", [1]);
        this.root.AddByteArray(this.prefix + "b", [2]);

        var names = this.root.GetNames(this.prefix);
        Assert.Equal([this.prefix + "a", this.prefix + "b"], names.Order());
        Assert.Contains(this.prefix + "a", this.root.GetNames());
        Assert.Empty(this.root.GetNames(Guid.NewGuid().ToString("N")));

        Assert.True(this.root.Remove(this.prefix + "a"));
        Assert.Equal([this.prefix + "b"], this.root.GetNames(this.prefix));
    }

    [Fact]
    public void AChildVaultTracksItsParentAndPassword()
    {
        var name = this.prefix + "child";
        Assert.True(this.root.TryAddVault(name, out var child, out var result));
        Assert.Equal(VaultResult.Success, result);
        Assert.Same(this.root, child.ParentVault);
        Assert.False(this.root.TryAddVault(name, out _, out result));
        Assert.Equal(VaultResult.AlreadyExists, result);

        child.SetPassword("pass");
        Assert.True(child.PasswordEquals("pass"));
        Assert.False(child.PasswordEquals("other"));

        Assert.True(this.root.TryGetVault(name, null, out var loaded, out result));
        Assert.Same(child, loaded);
        Assert.True(this.root.TryGetVault(name, "pass", out loaded, out result));
        Assert.False(this.root.TryGetVault(name, "wrong", out _, out result));
        Assert.Equal(VaultResult.PasswordMismatch, result);

        Assert.True(this.root.Remove(name));
        Assert.Null(child.ParentVault);
    }

    [Fact]
    public void TheModifiedFlagIsRaisedByEveryMutation()
    {
        var parent = new Vault(null!);
        Assert.False(parent.ModifiedFlag);
        parent.AddVault("child", out var child);
        Assert.True(parent.ModifiedFlag);

        AssertModified(() => child.AddByteArray("bytes", [1]));
        AssertModified(() => child.AddByteArray("bytes", [2])); // Replaces the item.
        AssertModified(() => child.TryAddByteArray("bytes2", [1], out _));
        AssertModified(() => child.AddObject("object", new ThrowingVaultObject()));
        AssertModified(() => child.TryAddObject("object2", new ThrowingVaultObject(), out _));
        AssertModified(() => child.AddVault("vault", out _));
        AssertModified(() => child.TryAddVault("vault2", out _, out _));
        AssertModified(() => child.Remove("bytes"));
        AssertModified(() => child.SetPassword("pass"));

        void AssertModified(Action mutation)
        {
            _ = parent.SerializeVault(); // Resets the flag of the child vault.
            Assert.False(child.ModifiedFlag);
            mutation();
            Assert.True(child.ModifiedFlag);
        }
    }

    [Fact]
    public void AnEncryptedChildVaultIsRestoredWithItsPassword()
    {
        var name = this.prefix + "encrypted";
        this.root.AddVault(name, out var child);
        child.SetPassword("secret");
        child.AddByteArray("inner", [9, 8, 7]);

        var copy = TinyhandSerializer.Deserialize<Vault>(TinyhandSerializer.Serialize(this.root))!;
        Assert.False(copy.TryGetVault(name, "wrong", out _, out var result));
        Assert.Equal(VaultResult.PasswordMismatch, result);

        Assert.True(copy.TryGetVault(name, "secret", out var restored, out result));
        Assert.True(restored.TryGetByteArray("inner", out var bytes, out result));
        Assert.Equal([9, 8, 7], bytes);
    }

    [Fact]
    public void GettingAVaultFromAnotherKindOfItemIsAKindMismatch()
    {// Not a password mismatch, which would make the caller ask for a password again and again.
        var name = this.prefix + "bytes";
        this.root.AddByteArray(name, [1, 2, 3]);

        Assert.False(this.root.TryGetVault(name, null, out _, out var result));
        Assert.Equal(VaultResult.KindMismatch, result);
        Assert.False(this.root.TryGetVault(name, "pass", out _, out result));
        Assert.Equal(VaultResult.KindMismatch, result);

        Assert.True(this.root.Remove(name));
    }

    [Fact]
    public void AnItemIsKeptWhenItsObjectCannotBeSerializedAgain()
    {
        var vault = new Vault(null!);
        var obj = new ThrowingVaultObject() { Value = 42, };
        vault.AddObject("item", obj);
        _ = vault.SerializeVault(); // The item now holds its serialized data.

        obj.ThrowOnSerialize = true;
        var data = vault.SerializeVault();
        obj.ThrowOnSerialize = false;

        Assert.True(vault.Contains("item"));
        Assert.True(PasswordEncryption.TryDecrypt(data, string.Empty, out var plaintext));
        Assert.True(TinyhandSerializer.TryDeserializeObject<Vault>(plaintext, out var restored));
        Assert.True(restored.TryGetObject<ThrowingVaultObject>("item", out var restoredObject, out _));
        Assert.Equal(42, restoredObject.Value); // The previously serialized data is saved.
    }

    [Fact]
    public void AStoredObjectIsNotReplacedByAnotherType()
    {
        var vault = new Vault(null!);
        var authority = new Authority(null, AuthorityLifecycle.Application, 0);
        vault.AddObject("item", authority);
        _ = vault.SerializeVault(); // The data of an Authority can be read as a SeedKey.

        Assert.False(vault.TryGetObject<SeedKey>("item", out var seedKey, out var result));
        Assert.Null(seedKey);
        Assert.Equal(VaultResult.KindMismatch, result);
        Assert.True(vault.TryGetObject<Authority>("item", out var stored, out _));
        Assert.Same(authority, stored);
    }

    [Fact]
    public void AChangeTwoLevelsDeepIsSaved()
    {
        var root = new Vault(null!);
        root.AddVault("a", out var a);
        a.AddVault("b", out _);

        root = SaveAndLoad(root); // No vault is modified.
        Assert.True(root.TryGetVault("a", null, out a!, out _));
        Assert.True(a.TryGetVault("b", null, out var b, out _));
        b.AddByteArray("item", [1, 2, 3]);
        root = SaveAndLoad(root);
        Assert.True(root.TryGetVault("a", null, out a!, out _));
        Assert.True(a.TryGetVault("b", null, out b, out _));
        Assert.True(b.TryGetByteArray("item", out var item, out _));
        Assert.Equal([1, 2, 3], item);

        b.SetPassword("new");
        root = SaveAndLoad(root);
        Assert.True(root.TryGetVault("a", null, out a!, out _));
        Assert.False(a.TryGetVault("b", string.Empty, out _, out var result));
        Assert.Equal(VaultResult.PasswordMismatch, result);
        Assert.True(a.TryGetVault("b", "new", out b, out _));
        Assert.True(b.Contains("item"));
    }

    [Fact]
    public void AnObjectThatIsChangedInAChildVaultIsSaved()
    {
        var root = new Vault(null!);
        root.AddVault("child", out var child);
        var obj = new ThrowingVaultObject() { Value = 1, };
        child.AddObject("item", obj);
        _ = root.SerializeVault();

        obj.Value = 2;
        root = SaveAndLoad(root);
        Assert.True(root.TryGetVault("child", null, out child!, out _));
        Assert.True(child.TryGetObject<ThrowingVaultObject>("item", out var restored, out _));
        Assert.Equal(2, restored.Value);
    }

    [Fact]
    public async Task AChangeWhileAChildVaultIsSavedIsWrittenByTheNextSave()
    {
        using var serializing = new ManualResetEventSlim();
        var root = new Vault(null!);
        root.AddVault("child", out var child);
        child.SetPassword("pass"); // The encryption takes tens of milliseconds.
        child.AddObject("object", new ThrowingVaultObject() { Serializing = serializing.Set, });

        var change = Task.Run(
            () =>
            {
                serializing.Wait(TestContext.Current.CancellationToken);
                child.AddByteArray("item", [1, 2, 3]);
            },
            TestContext.Current.CancellationToken);
        _ = root.SerializeVault();
        await change;

        root = SaveAndLoad(root);
        Assert.True(root.TryGetVault("child", "pass", out child!, out _));
        Assert.True(child.Contains("item"));
    }

    [Fact]
    public void AnUnchangedChildVaultIsNotEncryptedAgain()
    {// The salt is random, so the data is only equal if it has not been encrypted again.
        var root = new Vault(null!);
        root.AddVault("child", out var child);
        child.AddVault("grandchild", out var grandchild);
        grandchild.AddObject("item", new ThrowingVaultObject() { Value = 1, });

        var data = TinyhandSerializer.Serialize(root);
        Assert.Equal(data, TinyhandSerializer.Serialize(root));

        grandchild.AddByteArray("item2", [1]);
        Assert.NotEqual(data, TinyhandSerializer.Serialize(root));
    }

    private static Vault SaveAndLoad(Vault root)
    {
        Assert.True(PasswordEncryption.TryDecrypt(root.SerializeVault(), string.Empty, out var plaintext));
        Assert.True(TinyhandSerializer.TryDeserializeObject<Vault>(plaintext, out var restored));
        return restored;
    }
}

/// <summary>
/// The stored form of a <see cref="Vault"/>.
/// </summary>
/// <param name="Items">The items.</param>
[TinyhandObject]
public partial record VaultFormat([property: Key(0)] Dictionary<string, VaultFormatItem> Items);

/// <summary>
/// The stored form of an item.
/// </summary>
/// <param name="Kind">0: a byte array, 1: an object, 2: a vault.</param>
/// <param name="Data">The data.</param>
[TinyhandObject]
public partial record VaultFormatItem([property: Key(0)] int Kind, [property: Key(1)] byte[]? Data);

/// <summary>
/// An object for a vault that can make its own serialization fail (<see cref="ThrowOnSerialize"/>) or report it (<see cref="Serializing"/>).
/// </summary>
[TinyhandObject]
public partial class ThrowingVaultObject
{
    private int value;

    [Key(0)]
    public int Value
    {
        get
        {
            this.Serializing?.Invoke();
            return this.ThrowOnSerialize ? throw new InvalidOperationException() : this.value;
        }

        set
        {
            this.value = value;
        }
    }

    [IgnoreMember]
    public bool ThrowOnSerialize { get; set; }

    [IgnoreMember]
    public Action? Serializing { get; set; }
}
