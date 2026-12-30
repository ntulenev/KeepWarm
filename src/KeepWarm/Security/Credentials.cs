using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

using KeepWarm.Models;

using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;

namespace KeepWarm.Security;

/// <summary>
/// Provisions offline secrets and validates Identity v3 hash envelopes.
/// </summary>
internal static class Credentials
{
    /// <summary>
    /// Handles the offline credential commands without booting the server.
    /// </summary>
    /// <param name="args">
    /// Command line, without secret values.
    /// </param>
    /// <returns>
    /// Whether a CLI command was handled.
    /// </returns>
    internal static bool Run(string[] args)
    {
        var result = Execute(args, Console.Out, Console.Error, ReadMasked);
        if (result == null)
        {
            return false;
        }
        Environment.ExitCode = result.Value;
        return true;
    }

    /// <summary>
    /// Runs one offline command without changing process streams or exit state.
    /// </summary>
    /// <param name="args">
    /// Command name without any secrets.
    /// </param>
    /// <param name="output">
    /// Private destination for the generated values.
    /// </param>
    /// <param name="errors">
    /// Destination for diagnostics without credentials.
    /// </param>
    /// <param name="readPassword">
    /// Reads a supplied password only for the hashing command.
    /// </param>
    /// <returns>
    /// The command exit code or null when the host should handle the arguments.
    /// </returns>
    internal static int? Execute(string[] args, TextWriter output, TextWriter errors, Func<string> readPassword)
    {
        if (args is ["api-key"])
        {
            var key = Generate();
            output.WriteLine($"Bearer token (shown once) = {key}");
            output.WriteLine($"Token hash = {Digest(key)}");
        }
        else if (args is ["password"] or ["hash-password"])
        {
            var password = args[0] == "password" ? Generate() : readPassword();
            if (password.Length < MIN_LENGTH || !AdminPassword.IsValid(password))
            {
                errors.WriteLine($"Use {MIN_LENGTH} to {AdminPassword.LIMIT} characters with nonblank content.");
                return 1;
            }
            if (args[0] == "password")
            {
                output.WriteLine($"Password (shown once) = {password}");
            }

            output.WriteLine($"Password hash = {_hasher.HashPassword("", password)}");
        }
        else
        {
            return null;
        }

        return 0;
    }

    /// <summary>
    /// Creates a fresh opaque random value for a bearer credential.
    /// </summary>
    /// <returns>
    /// URL-safe secret.
    /// </returns>
    internal static string Generate() =>
        WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(KEY_BYTES));

    /// <summary>
    /// Derives the storage form of a high-entropy API token.
    /// </summary>
    /// <param name="token">
    /// Generated API key.
    /// </param>
    /// <returns>
    /// SHA-256 digest encoded as hexadecimal.
    /// </returns>
    internal static string Digest(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    /// <summary>
    /// Checks a stored password using the framework hasher.
    /// </summary>
    /// <param name="hash">
    /// Encoded Identity password hash.
    /// </param>
    /// <param name="password">
    /// Submitted password.
    /// </param>
    /// <returns>
    /// Whether the password matches.
    /// </returns>
    internal static bool Matches(string hash, string password) =>
        _hasher.VerifyHashedPassword("", hash, password) != PasswordVerificationResult.Failed;

    /// <summary>
    /// Accepts the Identity v3 format emitted by the setup command.
    /// </summary>
    /// <param name="hash">
    /// Configured hash.
    /// </param>
    /// <returns>
    /// Whether the envelope and work factor are supported.
    /// </returns>
    internal static bool Valid(string? hash)
    {
        const int envelope = 61, salt = 16, algorithm = 2;
        const int algorithmOffset = 1, roundsOffset = 5, saltOffset = 9;
        const int minRounds = 100_000, maxRounds = 2_000_000;
        Span<byte> data = stackalloc byte[envelope];
        return hash != null && Convert.TryFromBase64String(hash, data, out var size)
            && size == envelope && data[0] == 1
            && BinaryPrimitives.ReadUInt32BigEndian(data[algorithmOffset..]) == algorithm
            && BinaryPrimitives.ReadUInt32BigEndian(data[saltOffset..]) == salt
            && BinaryPrimitives.ReadUInt32BigEndian(data[roundsOffset..])
                is >= minRounds and <= maxRounds;
    }

    private static string ReadMasked()
    {
        if (Console.IsInputRedirected)
        {
            return Console.ReadLine() ?? "";
        }

        Console.Write("Password ");
        var buffer = new StringBuilder();
        while (true)
        {
            var key = Console.ReadKey(true);
            if (key.Key == ConsoleKey.Enter)
            {
                break;
            }

            if (key.Key == ConsoleKey.Backspace && buffer.Length > 0)
            {
                buffer.Length--;
            }
            else if (!char.IsControl(key.KeyChar))
            {
                _ = buffer.Append(key.KeyChar);
            }
        }
        Console.WriteLine();
        return buffer.ToString();
    }

    private const int KEY_BYTES = 32;
    private const int MIN_LENGTH = 12;
    private static readonly PasswordHasher<string> _hasher = new();
}
