namespace Accomodations.Services;

public sealed class AccountApiOptions
{
    // Independently HTTPS-only even when public discovery uses local HTTP in Development.
    public string BaseUrl { get; set; } = "https://localhost:7081/";
}
