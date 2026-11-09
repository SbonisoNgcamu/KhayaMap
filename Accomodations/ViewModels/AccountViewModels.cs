using System.ComponentModel.DataAnnotations;
using KhayaMap.Shared.Contracts.Requests;

namespace Accomodations.ViewModels;

public sealed class LoginViewModel : LoginRequest
{
    [StringLength(2048)] public string? ReturnUrl { get; set; }
}

public sealed class RegisterViewModel : RegisterRequest
{
    [Required, Compare(nameof(Password)), DataType(DataType.Password)] public string ConfirmPassword { get; set; } = "";
}
