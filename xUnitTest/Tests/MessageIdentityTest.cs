// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp.Content;
using Lp.T3cs;
using Netsphere.Crypto;
using Tinyhand;
using Tinyhand.IO;
using Xunit;

namespace xUnitTest;

/// <summary>
/// Tests <see cref="MessageIdentity"/>: a received text that is missing or too long is invalid, while the properties shorten a text that is set.
/// </summary>
public class MessageIdentityTest
{
    [Theory]
    [InlineData(64, 0, 256, true)]
    [InlineData(0, 64, 0, true)]
    [InlineData(65, 0, 0, false)]
    [InlineData(0, 65, 0, false)]
    [InlineData(0, 0, 257, false)]
    [InlineData(-1, 0, 0, false)]
    [InlineData(0, -1, 0, false)]
    [InlineData(0, 0, -1, false)]
    public void ReceivedTextsAreValidated(int nameLength, int titleLength, int contentLength, bool expected)
    {// -1: missing
        var writer = TinyhandWriter.CreateFromBytePool();
        try
        {
            writer.WriteArrayHeader(Identity.ReservedKeyCount + 3);
            writer.WriteNil(); // SourceIdentifier
            TinyhandSerializer.SerializeObject(ref writer, SeedKey.NewSignature().GetSignaturePublicKey(), TinyhandSerializerOptions.Standard);
            writer.WriteNil(); // Reserved
            foreach (var x in new[] { nameLength, titleLength, contentLength })
            {
                writer.Write(x < 0 ? null : new string('a', x));
            }

            var identity = TinyhandSerializer.Deserialize<MessageIdentity>(writer.FlushAndGetArray());
            Assert.NotNull(identity);
            Assert.True(identity.Originator.Validate());
            Assert.Equal(expected, identity.Validate());
        }
        finally
        {
            writer.Dispose();
        }
    }

    [Fact]
    public void AMessageOfAnUnknownTypeIsInvalid()
    {// For example, from a node with a later version
        var message = TinyhandSerializer.Deserialize<Message>(TinyhandSerializer.Serialize(new Message()))!;
        Assert.True(message.ValidateAndVerify());

        typeof(Message).GetProperty(nameof(Message.Type))!.SetValue(message, (Message.MessageType)1);
        message = TinyhandSerializer.Deserialize<Message>(TinyhandSerializer.Serialize(message))!;
        Assert.Equal(1, (int)message.Type);
        Assert.False(message.ValidateAndVerify());
    }

    [Fact]
    public void TheAccessorsLimitTheTexts()
    {
        var text = new string('a', 1_000);
        var identity = new MessageIdentity(default, SeedKey.NewSignature().GetSignaturePublicKey()) { Name = text, Title = text, Content = text, };
        Assert.Equal(64, identity.Name.Length);
        Assert.Equal(64, identity.Title.Length);
        Assert.Equal(256, identity.Content.Length);
        Assert.True(identity.Validate());
        Assert.True(TinyhandSerializer.Deserialize<MessageIdentity>(TinyhandSerializer.Serialize(identity))!.Validate());

        var empty = identity with { Name = string.Empty, Title = string.Empty, Content = string.Empty };
        Assert.True(empty.Validate());
        Assert.True(TinyhandSerializer.Deserialize<MessageIdentity>(TinyhandSerializer.Serialize(empty))!.Validate());
        Assert.False((identity with { Originator = default }).Validate());
    }
}
