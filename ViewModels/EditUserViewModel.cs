using System.ComponentModel.DataAnnotations;

namespace Machly.Web.ViewModels
{
    public class EditUserViewModel
    {
        public required string Id { get; set; } = string.Empty;
        
        [Required(ErrorMessage = "El nombre es requerido")]
        [Display(Name = "Nombre")]
        public required string Name { get; set; } = string.Empty;
        
        [Required(ErrorMessage = "El apellido es requerido")]
        [Display(Name = "Apellido")]
        public required string Lastname { get; set; } = string.Empty;
        
        [Required(ErrorMessage = "El email es requerido")]
        [EmailAddress(ErrorMessage = "El email no es válido")]
        [Display(Name = "Email")]
        public required string Email { get; set; } = string.Empty;
        
        [Display(Name = "Teléfono")]
        public string? Phone { get; set; }
        
        [Required(ErrorMessage = "El rol es requerido")]
        [Display(Name = "Rol")]
        public int Role { get; set; } // 0=ADMIN, 1=PROVIDER, 2=RENTER
        
        [Display(Name = "Verificado")]
        public bool Verified { get; set; }
        
        [Display(Name = "Foto de Perfil")]
        public IFormFile? Photo { get; set; }
        
        public string? PhotoUrl { get; set; }
    }
}

