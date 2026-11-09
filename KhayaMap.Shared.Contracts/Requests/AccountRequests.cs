using System.ComponentModel.DataAnnotations;

namespace KhayaMap.Shared.Contracts.Requests;

public enum RegistrationAccountType { Tenant = 0, Landlord = 1 }

public class LoginRequest
{
    [Required, EmailAddress, StringLength(256)] public string Email { get; set; } = "";
    [Required, StringLength(128), DataType(DataType.Password)] public string Password { get; set; } = "";
}

public class RegisterRequest : LoginRequest
{
    [Required, StringLength(100)] public string FirstName { get; set; } = "";
    [Required, StringLength(100)] public string LastName { get; set; } = "";
    [EnumDataType(typeof(RegistrationAccountType))] public RegistrationAccountType AccountType { get; set; }
}

// No user identifier, role or verification status can be supplied by a profile editor.
public sealed class UpdateProfileRequest
{
    [Required, StringLength(100)] public string FirstName { get; set; } = "";
    [Required, StringLength(100)] public string LastName { get; set; } = "";
    [StringLength(32), Phone] public string? PhoneNumber { get; set; }
    [StringLength(150)] public string? LandlordDisplayName { get; set; }
    [StringLength(2000)] public string? LandlordDescription { get; set; }
    [StringLength(32), Phone] public string? LandlordContactPhone { get; set; }
    [Required, StringLength(24)] public string Version { get; set; } = "";
    [StringLength(24)] public string? LandlordVersion { get; set; }
}
