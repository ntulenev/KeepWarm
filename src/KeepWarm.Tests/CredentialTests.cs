using KeepWarm.Security;

using Xunit;

namespace KeepWarm.Tests;

public sealed class CredentialTests
{
    [Theory]
    [InlineData("api-key")]
    [InlineData("password")]
    public void GeneratorEmitsOneSecretAndItsVerifiableHash(string command)
    {
        using var output = new StringWriter();
        using var errors = new StringWriter();
        var result = Credentials.Execute([command], output, errors, () => throw new InvalidOperationException());
        Assert.Equal(0, result);
        Assert.Empty(errors.ToString());
        var lines = output.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(2, lines.Length);
        var secret = lines[0].Split(" = ").Last();
        var hash = lines[1].Split(" = ").Last();
        Assert.True(secret.Length >= 32);
        Assert.False(hash.Contains(secret, StringComparison.Ordinal));
        if (command == "api-key")
        {
            Assert.True(Credentials.Digest(secret) == hash);
        }
        else
        {
            Assert.True(Credentials.Valid(hash));
            Assert.True(Credentials.Matches(hash, secret));
        }
    }

    [Fact]
    public void HashCommandNeverPrintsTheSuppliedPassword()
    {
        using var output = new StringWriter();
        using var errors = new StringWriter();
        var secret = Credentials.Generate();
        Assert.Equal(1, Credentials.Execute(["hash-password"], output, errors, () => secret[..11]));
        Assert.Empty(output.ToString());
        Assert.Contains("12", errors.ToString());
        Assert.False(errors.ToString().Contains(secret[..11], StringComparison.Ordinal));
        Assert.Equal(0, Credentials.Execute(["hash-password"], output, errors, () => secret));
        Assert.False(output.ToString().Contains(secret, StringComparison.Ordinal));
        var hash = output.ToString().Trim().Split(" = ").Last();
        Assert.True(Credentials.Matches(hash, secret));
        Assert.False(Credentials.Matches(hash, Credentials.Generate()));
    }

    [Theory]
    [InlineData("unknown")]
    [InlineData("api-key", "extra")]
    [InlineData("hash-password", "extra")]
    public void UnrecognizedArgumentsDoNotPromptOrWrite(params string[] args)
    {
        using var output = new StringWriter();
        Assert.Null(Credentials.Execute(args, output, output, () => throw new InvalidOperationException()));
        Assert.Empty(output.ToString());
    }
}
