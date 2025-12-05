using System.ComponentModel.DataAnnotations;

namespace Machly.Web.ViewModels
{
    public class ProfileViewModel
    {
        public required string Id { get; set; } = string.Empty;
        public required string Name { get; set; } = string.Empty;
        public required string Lastname { get; set; } = string.Empty;
        public required string Email { get; set; } = string.Empty;
        public string? Phone { get; set; }
        public string? PhotoUrl { get; set; }
        public string Role { get; set; } = string.Empty;
        public bool Verified { get; set; }
        
        // For file upload
        public IFormFile? Photo { get; set; }
    }
}
