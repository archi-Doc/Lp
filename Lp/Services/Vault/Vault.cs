// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Security;
using Arc.Collections;

namespace Lp.Services;

/// <summary>
/// Holds secrets by name: byte arrays, objects, and other vaults with their own passwords. The names are not case-sensitive.<br/>
/// Changes remain in memory until <see cref="VaultControl"/> saves them. The class is thread-safe.
/// </summary>
[TinyhandObject(UseServiceProvider = true, LockMemberName = nameof(lockObject))]
public sealed partial class Vault
{
    [TinyhandObject]
    private partial class Item
    {
        public enum Kind
        {
            ByteArray,
            Object,
            Vault,
        }

        public Item()
        {
        }

        public Item(byte[] data)
            => this.Set(data);

        public Item(ITinyhandSerializable? @object)
            => this.Set(@object);

        public Item(Vault vault)
            => this.Set(vault);

        #region FieldAndProperty

        [Key(0)]
        public Kind ItemKind { get; set; }

        [Key(1)]
        public byte[]? ByteArray { get; set; }

        [IgnoreMember]
        public ITinyhandSerializable? Object { get; set; }

        #endregion

        internal void Set(byte[] data)
        {
            this.ItemKind = Kind.ByteArray;
            this.ByteArray = data;
            this.Object = default;
        }

        internal void Set(ITinyhandSerializable? @object)
        {
            this.ItemKind = Kind.Object;
            this.ByteArray = default;
            this.Object = @object;
        }

        internal void Set(Vault vault)
        {
            this.ItemKind = Kind.Vault;
            this.ByteArray = default;
            this.Object = (ITinyhandSerializable)vault;
        }
    }

    #region FieldAndProperty

    private readonly VaultControl vaultControl;
    private readonly Lock lockObject = new();

    [IgnoreMember]
    public Vault? ParentVault { get; private set; }

    [IgnoreMember]
    public bool ModifiedFlag { get; private set; } // Since encryption in Vault (Argon2id) is a resource-intensive process, a modification flag is used to ensure that a vault is encrypted only when changes are made.

    [Key(0)]
    private OrderedMap<string, Item> nameToItem = new(StringComparer.InvariantCultureIgnoreCase);

    [IgnoreMember]
    private string password = string.Empty; // Consider SecureString

    #endregion

    public Vault(VaultControl vaultControl)
    {
        this.vaultControl = vaultControl;
    }

    public bool TryAdd<T>(string name, T obj, out VaultResult result)
        => this.TryAddByteArray(name, TinyhandSerializer.Serialize(obj), out result);

    /// <summary>
    /// Adds a byte array if no item has this name.
    /// </summary>
    /// <param name="name">The name of the item.</param>
    /// <param name="byteArray">The data. The vault keeps the array itself, so do not change it afterwards.</param>
    /// <param name="result">The result of the operation.</param>
    /// <returns><see langword="true"/> if the byte array has been added.</returns>
    public bool TryAddByteArray(string name, byte[] byteArray, out VaultResult result)
    {
        using (this.lockObject.EnterScope())
        {
            if (this.nameToItem.FindNode(name) is { } node)
            {// Already exists.
                result = VaultResult.AlreadyExists;
                return false;
            }
            else
            {
                this.nameToItem.Add(name, new Item(byteArray));
            }

            this.SetModifiedFlag();
            result = VaultResult.Success;
            return true;
        }
    }

    public void Add<T>(string name, T obj)
        => this.AddByteArray(name, TinyhandSerializer.Serialize(obj));

    /// <summary>
    /// Adds a byte array, or replaces the item that has this name.
    /// </summary>
    /// <param name="name">The name of the item.</param>
    /// <param name="byteArray">The data. The vault keeps the array itself, so do not change it afterwards.</param>
    public void AddByteArray(string name, byte[] byteArray)
    {
        using (this.lockObject.EnterScope())
        {
            if (this.nameToItem.FindNode(name) is { } node)
            {// Already exists.
                node.Value.Set(byteArray);
            }
            else
            {// New
                this.nameToItem.Add(name, new Item(byteArray));
            }

            this.SetModifiedFlag();
        }
    }

    public bool TryGet<T>(string name, [MaybeNullWhen(false)] out T obj, out VaultResult result)
    {
        if (!this.TryGetByteArray(name, out var byteArray, out result))
        {
            obj = default;
            return false;
        }

        if (TinyhandSerializer.TryDeserialize(byteArray, out obj))
        {
            return true;
        }

        result = VaultResult.DeserializationFailure;
        return false;
    }

    /// <summary>
    /// Tries to get a byte array by name.
    /// </summary>
    /// <param name="name">The name of the item.</param>
    /// <param name="byteArray">The data if successful. It is the array of the vault itself, so do not change it: unlike a change of an object, such a change is not noticed and may not be saved. Use <see cref="AddByteArray"/> to change the item.</param>
    /// <param name="result">The result of the operation.</param>
    /// <returns><see langword="true"/> if the byte array is found.</returns>
    public bool TryGetByteArray(string name, [MaybeNullWhen(false)] out byte[] byteArray, out VaultResult result)
    {
        using (this.lockObject.EnterScope())
        {
            if (!this.nameToItem.TryGetValue(name, out var item))
            {// Not found
                byteArray = default;
                result = VaultResult.NotFound;
                return false;
            }
            else if (item.ItemKind != Item.Kind.ByteArray ||
                item.ByteArray is null)
            {// Kind mismatch
                byteArray = default;
                result = VaultResult.KindMismatch;
                return false;
            }

            byteArray = item.ByteArray;
            result = VaultResult.Success;
            return true;
        }
    }

    public bool TryAddObject(string name, ITinyhandSerializable @object, out VaultResult result)
    {
        using (this.lockObject.EnterScope())
        {
            if (this.nameToItem.FindNode(name) is { } node)
            {// Already exists.
                result = VaultResult.AlreadyExists;
                return false;
            }
            else
            {
                this.nameToItem.Add(name, new Item(@object));
            }

            this.SetModifiedFlag();
            result = VaultResult.Success;
            return true;
        }
    }

    public void AddObject(string name, ITinyhandSerializable @object)
    {
        using (this.lockObject.EnterScope())
        {
            if (this.nameToItem.FindNode(name) is { } node)
            {// Already exists.
                node.Value.Set(@object);
            }
            else
            {// New
                this.nameToItem.Add(name, new Item(@object));
            }

            this.SetModifiedFlag();
        }
    }

    /// <summary>
    /// Tries to get an object by name.
    /// </summary>
    /// <typeparam name="TObject">The type of the object. It must be the type that was stored: the data does not hold its type, so another type with a compatible format is accepted after the vault has been loaded, and it replaces the data at the next save.</typeparam>
    /// <param name="name">The name of the object.</param>
    /// <param name="object">The object if successful.</param>
    /// <param name="result">The result of the operation. <see cref="VaultResult.KindMismatch"/> if the item is not an object, or if it is known to be an object of another type.</param>
    /// <returns><see langword="true"/> if the object is found.</returns>
    public bool TryGetObject<TObject>(string name, [MaybeNullWhen(false)] out TObject @object, out VaultResult result)
        where TObject : class, ITinyhandSerializable<TObject>
    {
        using (this.lockObject.EnterScope())
        {
            if (!this.nameToItem.TryGetValue(name, out var item))
            {// Not found
                @object = default;
                result = VaultResult.NotFound;
                return false;
            }
            else if (item.ItemKind != Item.Kind.Object)
            {// Kind mismatch
                @object = default;
                result = VaultResult.KindMismatch;
                return false;
            }

            // Object instance
            @object = item.Object as TObject;
            if (@object is not null)
            {
                result = VaultResult.Success;
                return true;
            }
            else if (item.Object is not null)
            {// Another type: deserializing the data would replace the object.
                result = VaultResult.KindMismatch;
                return false;
            }

            // Deserialize
            if (item.ByteArray is not null)
            {
                try
                {
                    @object = TinyhandSerializer.DeserializeObject<TObject>(item.ByteArray);
                    item.Object = @object as ITinyhandSerializable;
                }
                catch
                {
                }
            }

            if (@object is not null)
            {
                result = VaultResult.Success;
                return true;
            }
            else
            {
                result = VaultResult.DeserializationFailure;
                return false;
            }
        }
    }

    public bool TryAddVault(string name, [MaybeNullWhen(false)] out Vault vault, out VaultResult result)
    {
        using (this.lockObject.EnterScope())
        {
            if (this.nameToItem.FindNode(name) is { } node)
            {// Already exists.
                vault = default;
                result = VaultResult.AlreadyExists;
                return false;
            }
            else
            {
                vault = new(this.vaultControl);
                vault.Initialize(this, string.Empty);
                vault.SetModifiedFlag(); // An empty vault is also saved.
                this.nameToItem.Add(name, new Item(vault));
            }

            this.SetModifiedFlag();
            result = VaultResult.Success;
            return true;
        }
    }

    public void AddVault(string name, out Vault vault)
    {
        using (this.lockObject.EnterScope())
        {
            vault = new(this.vaultControl);
            vault.Initialize(this, string.Empty);
            vault.SetModifiedFlag(); // An empty vault is also saved.
            if (this.nameToItem.FindNode(name) is { } node)
            {// Already exists.
                node.Value.Set(vault);
            }
            else
            {// New
                this.nameToItem.Add(name, new Item(vault));
            }

            this.SetModifiedFlag();
        }
    }

    /// <summary>
    /// Tries to get a vault by name and password.
    /// </summary>
    /// <param name="name">The name of the vault.</param>
    /// <param name="password">The password of the vault. The vault is returned only if the password is correct.<br/>
    /// If it is <see langword="null"/>, a vault that has already been decrypted is returned without a check. Otherwise, an empty password is tried.</param>
    /// <param name="vault">The vault if successful.</param>
    /// <param name="result">The result of the operation. <see cref="VaultResult.PasswordMismatch"/> if another password is necessary.</param>
    /// <returns><see langword="true"/> if the vault is found and could be decrypted, or was already decrypted.</returns>
    public bool TryGetVault(string name, string? password, [MaybeNullWhen(false)] out Vault vault, out VaultResult result)
    {
        using (this.lockObject.EnterScope())
        {
            if (!this.nameToItem.TryGetValue(name, out var item))
            {// Not found
                vault = default;
                result = VaultResult.NotFound;
                return false;
            }
            else if (item.ItemKind != Item.Kind.Vault)
            {// Kind mismatch (decrypting other data would be reported as a password mismatch).
                vault = default;
                result = VaultResult.KindMismatch;
                return false;
            }

            // Object instance
            vault = item.Object as Vault;
            if (vault is not null)
            {
                if (password is null ||
                    vault.PasswordEquals(password))
                {
                    result = VaultResult.Success;
                    return true;
                }
                else
                {
                    result = VaultResult.PasswordMismatch;
                    vault = default;
                    return false;
                }
            }

            if (item.ByteArray is null)
            {
                result = VaultResult.NotFound;
                vault = default;
                return false;
            }

            // Decrypt
            password ??= string.Empty;
            if (!PasswordEncryption.TryDecrypt(item.ByteArray, password, out var plaintext))
            {// Decryption failed
                result = VaultResult.PasswordMismatch;
                vault = default;
                return false;
            }

            // Deserialize
            if (!TinyhandSerializer.TryDeserializeObject<Vault>(plaintext, out vault))
            {// Deserialize failed
                result = VaultResult.DeserializationFailure;
                vault = default;
                return false;
            }

            vault.Initialize(this, password);
            item.Object = vault;
            result = VaultResult.Success;
            return true;
        }
    }

    public bool Contains(string name)
    {
        using (this.lockObject.EnterScope())
        {
            return this.nameToItem.ContainsKey(name);
        }
    }

    public bool Remove(string name)
    {
        using (this.lockObject.EnterScope())
        {
            return this.RemoveInternal(name);
        }
    }

    public string[] GetNames(string prefix)
    {
        using (this.lockObject.EnterScope())
        {
            (var lower, var upper) = this.nameToItem.GetRange(prefix, prefix + "\uffff");
            if (lower == null || upper == null)
            {
                return Array.Empty<string>();
            }

            // Count the nodes in the range first so that the result array is allocated exactly once.
            var count = 0;
            var node = lower;
            while (node != null)
            {
                count++;
                if (node == upper)
                {
                    break;
                }

                node = node.Next;
            }

            var names = new string[count];
            var index = 0;
            while (lower != null)
            {
                names[index++] = lower.Key; // list.Add(node.Key.Substring(prefix.Length));

                if (lower == upper)
                {
                    break;
                }
                else
                {
                    lower = lower.Next;
                }
            }

            return names; // this.nameToItem.Where(x => x.Key.StartsWith(prefix)).Select(x => x.Key).ToArray();
        }
    }

    public string[] GetNames()
    {
        using (this.lockObject.EnterScope())
        {
            var names = new string[this.nameToItem.Count];
            var index = 0;
            foreach ((var key, _) in this.nameToItem)
            {
                names[index++] = key;
            }

            return names;
        }
    }

    public bool PasswordEquals(string password)
    {
        using (this.lockObject.EnterScope())
        {
            return this.password == password;
        }
    }

    public void SetPassword(string newPassword)
    {
        using (this.lockObject.EnterScope())
        {
            this.password = newPassword;
            this.SetModifiedFlag();
        }
    }

    internal byte[] SerializeVault()
    {
        var plaintext = TinyhandSerializer.SerializeObject(this);
        PasswordEncryption.Encrypt(plaintext, this.password, out var ciphertext);
        return ciphertext;
    }

    /// <summary>
    /// Reads another version of this vault that is encrypted with the same password.
    /// </summary>
    /// <param name="ciphertext">The encrypted vault.</param>
    /// <param name="version">The other version if successful.</param>
    /// <returns><see langword="true"/> if the password is the same and the data is valid.</returns>
    internal bool TryReadVersion(byte[] ciphertext, [MaybeNullWhen(false)] out Vault version)
    {
        version = default;
        return PasswordEncryption.TryDecrypt(ciphertext, this.password, out var plaintext) &&
            TinyhandSerializer.TryDeserializeObject<Vault>(plaintext, out version);
    }

    /// <summary>
    /// Determines whether every item of another version is also in this vault with the same data. Nested vaults are compared in their encrypted form.
    /// </summary>
    /// <param name="version">The other version, which has just been read.</param>
    /// <returns><see langword="true"/> if no item of the other version is missing in the last serialized data of this vault.</returns>
    internal bool Covers(Vault version)
    {
        using (this.lockObject.EnterScope())
        {
            foreach ((var key, var x) in version.nameToItem)
            {
                if (x.ByteArray is null)
                {// The item could not be saved.
                    continue;
                }

                if (!this.nameToItem.TryGetValue(key, out var item) ||
                    item.ItemKind != x.ItemKind ||
                    item.ByteArray is null ||
                    !item.ByteArray.SequenceEqual(x.ByteArray))
                {
                    return false;
                }
            }

            return true;
        }
    }

    /// <summary>
    /// Serializes and encrypts this vault if it, one of its objects or a vault below it has changed since the last call.<br/>
    /// If the encryption fails, the vault remains modified, so the next save tries again.
    /// </summary>
    /// <param name="ciphertext">The encrypted vault, or <see langword="null"/> if nothing has changed.</param>
    /// <returns><see langword="true"/> if the vault has changed.</returns>
    internal bool TrySerializeModified([MaybeNullWhen(false)] out byte[] ciphertext)
    {
        using (this.lockObject.EnterScope())
        {// A change waits until the flag has been reset, so it is not missed by the next save. The lock is recursive, and it is always taken from the parent to the child.
            var plaintext = TinyhandSerializer.SerializeObject(this); // Sets the flag if an object or a nested vault has changed.
            if (!this.ModifiedFlag)
            {
                ciphertext = default;
                return false;
            }

            PasswordEncryption.Encrypt(plaintext, this.password, out ciphertext);
            this.ResetModifiedFlag();
            return true;
        }
    }

    internal void Initialize(Vault? parentVault, string password)
    {
        this.ParentVault = parentVault;
        this.password = password;
    }

    internal void SetModifiedFlag() => this.ModifiedFlag = true;

    [TinyhandOnSerializing]
    private void OnBeforeSerialize()
    {
        List<string>? toDelete = default;
        foreach ((var key, var x) in this.nameToItem)
        {
            try
            {
                if (x.ItemKind == Item.Kind.Object)
                {// Object
                    if (x.Object is ITinyhandSerializable value)
                    {
                        var newByteArray = x.Object.Serialize();
                        if (x.ByteArray is null ||
                            !newByteArray.SequenceEqual(x.ByteArray))
                        {// Not identical
                            x.ByteArray = newByteArray;
                            this.SetModifiedFlag();
                        }
                    }
                    else if (x.ByteArray is null)
                    {// Invlaid
                        toDelete ??= new();
                        toDelete.Add(key);
                    }
                }
                else if (x.ItemKind == Item.Kind.Vault)
                {// Vault
                    if (x.Object is Vault vault)
                    {
                        if (vault.TrySerializeModified(out var ciphertext))
                        {// Modified
                            x.ByteArray = ciphertext;
                            this.SetModifiedFlag();
                        }
                    }
                    else if (x.ByteArray is null)
                    {// Invlaid
                        toDelete ??= new();
                        toDelete.Add(key);
                    }
                }
            }
            catch (Exception e)
            {// The previously serialized data, if any, is kept, and the item is retried on the next save.
                this.vaultControl?.LogItemFailure(key, e);
            }
        }

        if (toDelete is not null)
        {// Delete invalid items.
            foreach (var x in toDelete)
            {
                this.RemoveInternal(x);
            }

            this.SetModifiedFlag();
        }
    }

    private bool RemoveInternal(string name)
    {
        if (this.nameToItem.FindNode(name) is { } node)
        {
            if (node.Value.ItemKind == Item.Kind.Vault &&
                node.Value.Object is Vault vault)
            {
                vault.ParentVault = default;
            }

            this.nameToItem.RemoveNode(node);
            this.SetModifiedFlag();
            return true;
        }
        else
        {
            return false;
        }
    }

    private void ResetModifiedFlag() => this.ModifiedFlag = false;
}
