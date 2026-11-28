namespace E_Commerce.Infrastructure.Options;

public class ReservationOptions
{
    public const string SectionName = "Reservation";

    // How long stock stays reserved while the customer has not paid.
    public int ExpiryMinutes { get; set; } = 30;

    public int ScanIntervalMinutes { get; set; } = 1;

    public int BatchSize { get; set; } = 100;
}
