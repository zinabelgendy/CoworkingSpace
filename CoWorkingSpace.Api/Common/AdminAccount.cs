using CoWorkingSpace.Api.Data;
using CoWorkingSpace.Api.Domain.Entities;
using CoWorkingSpace.Api.Features.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace CoWorkingSpace.Api.Common;

/// <summary>
/// The one account that manages every workspace. It lives only in the
/// database, its password only as a salted hash: no code, setting or file
/// holds it. Nobody can sign up as admin, and no request can make an account
/// one. Whoever runs the server sets it, typing the password when asked:
///
///     docker compose run --rm api set-admin admin@example.com
///
/// The same command replaces a forgotten password or moves the admin to
/// another email. Its password can't be reset by email and it can't log in
/// with Google, so owning the mailbox doesn't open it.
/// </summary>
public static class AdminAccount
{
    public const string Role = "Admin";
    public const int MinPasswordLength = 14;
    const string Command = "set-admin";

    public static readonly string TooShort =
        $"The admin's password needs at least {MinPasswordLength} characters.";

    /// <summary>Runs "set-admin" when the server was started for it. False: start normally.</summary>
    public static async Task<bool> RunCommandAsync(IServiceProvider services, string[] args)
    {
        if (args.FirstOrDefault() != Command) return false;
        try
        {
            if (args is not [_, var email] || !email.Contains('@'))
                throw new InvalidOperationException($"Use it like this: {Command} admin@example.com");
            await SetAsync(services, email.Trim(), AskPassword());
            Console.WriteLine("The admin is saved. Every earlier admin login ends within a minute.");
        }
        catch (InvalidOperationException wrong)
        {
            Console.Error.WriteLine(wrong.Message);
            Environment.ExitCode = 1;
        }
        return true;
    }

    /// <summary>Makes this account the only admin, with this password. All of it or nothing.</summary>
    static async Task SetAsync(IServiceProvider services, string email, string password)
    {
        if (password.Length < MinPasswordLength) throw new InvalidOperationException(TooShort);

        var users = services.GetRequiredService<UserManager<ApplicationUser>>();
        var sessions = services.GetRequiredService<AuthSessions>();
        var db = services.GetRequiredService<AppDbContext>();
        await using var all = await db.Database.BeginTransactionAsync();

        var admin = await users.FindByEmailAsync(email);
        if (admin is null)
        {
            admin = new ApplicationUser { UserName = email, Email = email };
            Check(await users.CreateAsync(admin));
        }
        else if (await db.Workspaces.AnyAsync(w => w.OwnerUserId == admin.Id))
            throw new InvalidOperationException(
                "This email already has a workspace of its own. Use another email for the admin.");

        foreach (var old in await users.GetUsersInRoleAsync(Role))
        {
            if (old.Id == admin.Id) continue;
            Check(await users.RemoveFromRoleAsync(old, Role));
            await sessions.RevokeAllAsync(old.Id);
        }

        // Someone may have signed up with this email before it became the
        // admin's: nothing they could log in with stays.
        Check(await users.RemoveFromRolesAsync(admin, await users.GetRolesAsync(admin)));
        foreach (var login in await users.GetLoginsAsync(admin))
            Check(await users.RemoveLoginAsync(admin, login.LoginProvider, login.ProviderKey));
        if (await users.HasPasswordAsync(admin)) Check(await users.RemovePasswordAsync(admin));
        Check(await users.AddPasswordAsync(admin, password));
        admin.EmailConfirmed = true;
        Check(await users.UpdateAsync(admin));
        await sessions.RevokeAllAsync(admin.Id);
        Check(await users.AddToRoleAsync(admin, Role));
        await all.CommitAsync();
    }

    /// <summary>
    /// Typed twice without showing it, or one line from a pipe. Never an
    /// argument: those stay in the shell's history and the process list.
    /// </summary>
    static string AskPassword()
    {
        if (Console.IsInputRedirected) return Console.ReadLine() ?? "";
        var password = ReadHidden("New admin password: ");
        if (password != ReadHidden("The same again: "))
            throw new InvalidOperationException("The two passwords are not the same. Nothing changed.");
        return password;
    }

    static string ReadHidden(string label)
    {
        Console.Write(label);
        var typed = "";
        while (Console.ReadKey(intercept: true) is { Key: not ConsoleKey.Enter } key)
        {
            if (key.Key == ConsoleKey.Backspace) typed = typed.Length > 0 ? typed[..^1] : typed;
            else if (!char.IsControl(key.KeyChar)) typed += key.KeyChar;
        }
        Console.WriteLine();
        return typed;
    }

    static void Check(IdentityResult result)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException("Nothing changed. " +
                string.Join(" ", result.Errors.Select(e => e.Description)));
    }
}
