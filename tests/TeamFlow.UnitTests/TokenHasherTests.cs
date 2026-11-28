using FluentAssertions;
using TeamFlow.Application.Common;

namespace TeamFlow.UnitTests;

public sealed class TokenHasherTests
{
    [Fact]
    public void Hash_is_deterministic_and_does_not_contain_raw_token()
    {
        const string token = "sensitive-refresh-token";
        var first = TokenHasher.Hash(token);
        var second = TokenHasher.Hash(token);

        first.Should().Be(second);
        first.Should().HaveLength(64);
        first.Should().NotContain(token);
    }

    [Fact]
    public void New_tokens_are_url_safe_and_unique()
    {
        var tokens = Enumerable.Range(0, 100).Select(_ => TokenHasher.NewToken()).ToArray();

        tokens.Should().OnlyHaveUniqueItems();
        tokens.Should().OnlyContain(token => token.All(character =>
            char.IsAsciiLetterOrDigit(character) || character == '-' || character == '_'));
    }
}
