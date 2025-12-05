using System.Text.Json.Serialization;
using Machly.Web.Services;

namespace Machly.Web.ViewModels
{
    public class UserViewModel
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty; // Puede ser string vacío según la API
        public string Lastname { get; set; } = string.Empty; // Puede ser string vacío según la API
        public string Email { get; set; } = string.Empty;
        public string? Phone { get; set; }
        
        [JsonConverter(typeof(RoleIntToStringConverter))]
        public string Role { get; set; } = string.Empty; // Enum string: "Admin", "Provider", "Renter"
        
        public string? PhotoUrl { get; set; }
        public bool Verified { get; set; }
        public bool IsVerified => Verified; // For view compatibility
        public DateTime CreatedAt { get; set; }
    }
}
