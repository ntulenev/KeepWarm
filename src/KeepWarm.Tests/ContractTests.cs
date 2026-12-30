using System.Text.Json;

using KeepWarm.Abstractions.Application;
using KeepWarm.Models;
using KeepWarm.Security;

using Microsoft.AspNetCore.Identity;

using Xunit;

namespace KeepWarm.Tests;

public sealed class ContractTests
{
    [Fact]
    public void PortsUseDomainTypesForTextIdentifiersAndBusinessNumbers()
    {
        var contracts = typeof(IAccess).Assembly.GetTypes().Where(t => t.IsInterface);
        foreach (var method in contracts.SelectMany(t => t.GetMethods()))
        {
            Check(method.ReturnType, false);
            foreach (var parameter in method.GetParameters())
            {
                Check(parameter.ParameterType, true);
            }

            void Check(Type type, bool input)
            {
                var count = !input && (type == typeof(int) || type == typeof(long));
                Assert.False(type == typeof(string) || type == typeof(Guid) || type == typeof(decimal) ||
                    (type.IsPrimitive && !count && type != typeof(bool) && type != typeof(void)),
                    $"{method.DeclaringType}.{method.Name} has untyped {type}");
                if (type.GetElementType() is { } element)
                {
                    Check(element, input);
                }
                foreach (var argument in type.GetGenericArguments())
                {
                    Check(argument, input);
                }
            }
        }
    }

    [Fact]
    public void FollowStoredValuesThroughEveryApplicationAndRepositoryContract()
    {
        var seen = new HashSet<Type>();
        var contracts = typeof(IAccess).Assembly.GetTypes().Where(t => t.IsInterface);
        foreach (var method in contracts.SelectMany(t => t.GetMethods()))
        {
            Visit(method.ReturnType);
            foreach (var parameter in method.GetParameters())
            {
                Visit(parameter.ParameterType);
            }
        }

        Assert.Contains(typeof(Run), seen);
        Assert.Contains(typeof(ChannelResult), seen);
        Assert.Contains(typeof(ScheduleEvidence), seen);

        void Visit(Type type)
        {
            if (!seen.Add(type))
            {
                return;
            }

            if (type.GetElementType() is { } element)
            {
                Visit(element);
            }

            foreach (var argument in type.GetGenericArguments())
            {
                Visit(argument);
            }

            if (type.Assembly != typeof(JobName).Assembly)
            {
                return;
            }

            foreach (var property in type.GetProperties().Where(p => p.GetMethod?.IsStatic == false))
            {
                var value = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
                if (property.Name is "Login" or "Password" or "Name" or "Description" or "Portal" or
                    "JobId" or "Revision" or "Error" or "Skip" or "Trigger" or "Method" or "Url" or
                    "Timeout" or "Outcome" or "Reason" or "Channel" or "Code" or "ExpectedCode")
                {
                    Assert.True(value.Assembly == typeof(JobName).Assembly,
                        $"{type.Name}.{property.Name} lost its domain type and exposes {value.Name}");
                }

                Visit(value);
            }
        }
    }

    [Fact]
    public void AccountNamesAreValidatedBeforeLookupAndAtStartup()
    {
        var atLimit = new string('a', 100);
        Assert.Equal(atLimit, new AdminLogin(atLimit).Value);
        Assert.Equal(atLimit, new AgentName(atLimit).Value);
        foreach (var value in new[] { null, "", " ", " padded", "padded ", "a:b", "a\0b",
            "x\ny", atLimit + "a", new string('x', 100500) })
        {
            _ = Assert.Throws<InvalidFieldException>(() => new AdminLogin(value));
            _ = Assert.Throws<InvalidFieldException>(() => new AgentName(value));
        }
        var settings = new AccessOptions
        {
            Tokens = { ["bot"] = Credentials.Digest(Credentials.Generate()) },
            Admins = { [atLimit] = new PasswordHasher<string>().HashPassword("", Credentials.Generate()) }
        };
        Assert.True(settings.Valid());
        settings.Permissions.Add("bot", ["admin"]);
        Assert.False(settings.Valid());
        settings.Permissions.Clear();
        settings.Tokens.Add(atLimit + "a", Credentials.Digest(Credentials.Generate()));
        Assert.False(settings.Valid());
    }

    [Fact]
    public void SecretValuesCannotLeakViaFormattingOrJson()
    {
        foreach (var value in new[] { null, "", " ", "a\0b", new string('x', 1025) })
        {
            _ = Assert.Throws<InvalidFieldException>(() => new AdminPassword(value));
            _ = Assert.Throws<InvalidFieldException>(() => new ApiToken(value));
        }
        var secret = new string('a', 1024);
        var password = new AdminPassword(secret);
        var token = new ApiToken(secret);
        Assert.Equal(secret, password.Reveal());
        Assert.Equal(secret, token.Reveal());
        Assert.Equal("[redacted]", password.ToString());
        Assert.Equal("[redacted]", token.ToString());
        Assert.Equal("{}", JsonSerializer.Serialize(password));
        Assert.Equal("{}", JsonSerializer.Serialize(token));
        _ = Assert.Throws<InvalidFieldException>(() => new ApiToken("two words"));
        Assert.Equal("  exact  ", new AdminPassword("  exact  ").Reveal());
    }

    [Fact]
    public void CommandsSettingsAndNotificationsRejectOutOfDomainValues()
    {
        _ = Assert.Throws<InvalidFieldException>(() => new AgentGrant("admin"));
        _ = Assert.Throws<InvalidFieldException>(() => new AuditActor("admin:"));
        _ = Assert.Throws<InvalidFieldException>(() => new AuditAction("run"));
        _ = Assert.Throws<InvalidFieldException>(() => new AuditSequence(0));
        _ = Assert.Throws<InvalidFieldException>(() => new RetentionDays(366));
        _ = Assert.Throws<InvalidFieldException>(() => new FailureThreshold(101));
        _ = Assert.Throws<InvalidFieldException>(() => new ScheduleAction("retention"));
        _ = Assert.Throws<InvalidFieldException>(() => new DeliveryChannel("combined"));
        _ = Assert.Throws<InvalidFieldException>(() => new DeliveryOutcome("pending"));
        _ = Assert.Throws<InvalidFieldException>(() => new DigestCadence("test"));
        _ = Assert.Throws<InvalidFieldException>(() => new DeliveryKey("not valid"));
        _ = Assert.Throws<InvalidFieldException>(() => new DeliveryKind("telegram"));
        _ = Assert.Throws<InvalidFieldException>(() => new CommandOwner("admin:robot"));
        _ = Assert.Throws<InvalidFieldException>(() => new IdempotencyKey(new string('a', 129)));
        _ = Assert.Throws<InvalidFieldException>(() => new DraftFingerprint("bad"));
        _ = Assert.Throws<RejectedException>(() => new ConfirmationToken("bad"));
        Assert.Equal(365, new RetentionDays(365).Value);
        Assert.Equal(100, new FailureThreshold(100).Value);
    }
}
