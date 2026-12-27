// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Text.RegularExpressions;
using Lp;
using Tinyhand;
using Tinyhand.Tree;
using Xunit;

namespace xUnitTest;

/// <summary>
/// Tests the English and Japanese strings: both have the same keys and placeholders, and the same prompts end with a separator.
/// </summary>
public partial class StringResourceTest
{// A text that exists only in English is shown in English, and a missing placeholder hides a value.
    private static readonly KeyValuePair<string, string>[] English = Load("en");
    private static readonly KeyValuePair<string, string>[] Japanese = Load("ja");

    [Fact]
    public void BothLanguagesHaveTheSameKeysInTheSameOrder()
    {
        Assert.NotEmpty(English);
        Assert.Distinct(English.Select(x => x.Key));
        Assert.Equal(English.Select(x => x.Key), Japanese.Select(x => x.Key));
    }

    [Fact]
    public void BothLanguagesHaveTheSamePlaceholders()
        => Assert.Equal(English.Select(x => (x.Key, Placeholders(x.Value))), Japanese.Select(x => (x.Key, Placeholders(x.Value))));

    [Fact]
    public void ThePromptsOfBothLanguagesEndWithASeparator()
    {// The input follows the prompt in the same line.
        var english = English.Where(x => x.Value.EndsWith(": ")).Select(x => x.Key).ToArray();
        Assert.Contains("Dialog.Password.Enter", english);
        Assert.Equal(english, Japanese.Where(x => x.Value.EndsWith(": ")).Select(x => x.Key));
    }

    private static string Placeholders(string text)
        => string.Join(' ', PlaceholderRegex().Matches(text).Select(x => x.Value).Order());

    [GeneratedRegex(@"\{\d+\}")]
    private static partial Regex PlaceholderRegex();

    private static KeyValuePair<string, string>[] Load(string language)
    {
        using var stream = typeof(LpUnit).Assembly.GetManifestResourceStream($"Lp.Misc.Strings.strings-{language}.tinyhand")!;
        return Enumerate(string.Empty, (Tinyhand.Tree.Group)TinyhandParser.Parse(stream)).ToArray();
    }

    private static IEnumerable<KeyValuePair<string, string>> Enumerate(string prefix, Tinyhand.Tree.Group group)
    {
        foreach (var x in group.OfType<Assignment>())
        {
            var key = prefix + ((IdentifierValue)x.LeftElement!).Utf16;
            var texts = x.RightElement is Tinyhand.Tree.Group subgroup ? Enumerate($"{key}.", subgroup) : [new(key, ((StringValue)x.RightElement!).Utf16)];
            foreach (var y in texts)
            {
                yield return y;
            }
        }
    }
}
