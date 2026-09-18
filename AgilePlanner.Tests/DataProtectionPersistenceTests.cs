using AgilePlanner.DataAccess.PlannerContext.Data;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Linq;

namespace AgilePlanner.Tests;

/// <summary>
/// The Data Protection keyring survives the process that created it.
/// </summary>
/// <remarks>
/// This is the prerequisite plugin settings rest on (Specs/FrontendPlugins.md): secrets are
/// encrypted with this keyring, and the default keeps it in the container filesystem - so an
/// upgrade that replaces the container turns every stored secret into undecryptable ciphertext.
///
/// The failure is nasty because encrypting and decrypting both work perfectly within one process,
/// which is every test and every local run. It only appears after a deployment, as secrets that
/// are simply wrong. So the test has to do the one thing that reproduces it: protect with one
/// provider, throw it away, and unprotect with a completely separate one.
/// </remarks>
public class DataProtectionPersistenceTests
{
    /// <summary>
    /// A provider configured exactly as Program.cs configures the API's.
    /// </summary>
    private static ServiceProvider NewHost(ApplicationDbContext db)
    {
        var services = new ServiceCollection();
        services.AddSingleton(db);
        services.AddDataProtection()
            .SetApplicationName("AgilePlanner")
            .PersistKeysToDbContext<ApplicationDbContext>();
        return services.BuildServiceProvider();
    }

    [Fact]
    public void ASecretEncryptedByOneProcessIsReadableByTheNext()
    {
        using var db = InMemoryDb.NewContext(nameof(ASecretEncryptedByOneProcessIsReadableByTheNext));
        const string secret = "gitea-service-account-token";

        string protectedValue;
        using (var first = NewHost(db))
        {
            protectedValue = first.GetDataProtectionProvider()
                .CreateProtector("PluginSettings").Protect(secret);
        }

        // A different provider over the same database - what a replaced container, or a second
        // replica, actually is.
        using var second = NewHost(db);
        var recovered = second.GetDataProtectionProvider()
            .CreateProtector("PluginSettings").Unprotect(protectedValue);

        Assert.Equal(secret, recovered);
    }

    [Fact]
    public void TheKeyringIsInTheDatabase()
    {
        using var db = InMemoryDb.NewContext(nameof(TheKeyringIsInTheDatabase));
        using var host = NewHost(db);

        host.GetDataProtectionProvider().CreateProtector("PluginSettings").Protect("x");

        // Guards the guard: without this, the test above would still pass if the keyring silently
        // fell back to the filesystem, because both providers run on the same machine.
        Assert.NotEmpty(db.DataProtectionKeys.ToList());
    }

    [Fact]
    public void ADifferentApplicationNameCannotReadTheSecret()
    {
        using var db = InMemoryDb.NewContext(nameof(ADifferentApplicationNameCannotReadTheSecret));

        string protectedValue;
        using (var first = NewHost(db))
        {
            protectedValue = first.GetDataProtectionProvider()
                .CreateProtector("PluginSettings").Protect("secret");
        }

        // Why Program.cs sets the application name explicitly. It is part of every key's purpose
        // chain, so letting it default to the entry assembly name means renaming the assembly
        // orphans every secret already stored - with the keyring still sitting right there.
        var services = new ServiceCollection();
        services.AddSingleton(db);
        services.AddDataProtection()
            .SetApplicationName("SomethingElse")
            .PersistKeysToDbContext<ApplicationDbContext>();
        using var renamed = services.BuildServiceProvider();

        Assert.ThrowsAny<Exception>(() => renamed.GetDataProtectionProvider()
            .CreateProtector("PluginSettings").Unprotect(protectedValue));
    }
}
