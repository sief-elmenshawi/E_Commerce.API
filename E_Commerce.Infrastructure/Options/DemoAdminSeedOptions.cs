namespace E_Commerce.Infrastructure.Options;

/// <summary>
/// Demo-only administrator. It is never created outside Development, and only when explicitly enabled.
/// </summary>
public class DemoAdminSeedOptions
{
    public const string SectionName = "Seed:DemoAdmin";

    public bool Enabled { get; set; }

    public string Email { get; set; } = string.Empty;

    public string UserName { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public string Password { get; set; } = string.Empty;
}
