using System.ComponentModel.DataAnnotations;

namespace Shared.Application.Security
{
    /// <summary>
    /// JWT settings shared by every service: the Identity service signs tokens with them and
    /// the other services validate tokens with the same values.
    /// </summary>
    public class JwtSettings
    {
        public const string SectionName = "Jwt";

        [Required, MinLength(32)]
        public string SecretKey { get; set; } = string.Empty;

        [Range(1, int.MaxValue)]
        public int ExpirationMinutes { get; set; } = 60;

        [Required]
        public string Issuer { get; set; } = string.Empty;

        [Required]
        public string Audience { get; set; } = string.Empty;
    }
}
