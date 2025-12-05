using System.ComponentModel.DataAnnotations;

namespace Machly.Web.ViewModels
{
    public class CreateMachineViewModel
    {
        public string? Id { get; set; } // For Edit

        [Required]
        [StringLength(100, MinimumLength = 5, ErrorMessage = "El título debe tener al menos 5 caracteres (requisito de la API).")]
        public required string Title { get; set; } = string.Empty;

        [Required]
        [StringLength(500, MinimumLength = 10, ErrorMessage = "La descripción es obligatoria y debe tener al menos 10 caracteres (requisito de la API).")]
        public required string Description { get; set; } = string.Empty;

        [Required]
        public string Category { get; set; } = string.Empty; // Enum string: "Servicios", "Semillas", "Caña"

        public required CategoryDataViewModel CategoryData { get; set; } = new CategoryDataViewModel();

        public required LocationViewModel Location { get; set; } = new LocationViewModel();

        // For file upload in Create/Edit view
        public List<IFormFile>? Photos { get; set; }
        
        // For editing photos (Edit view only)
        public List<string>? ExistingPhotos { get; set; }
        public List<IFormFile>? NewPhotos { get; set; }
        public List<string>? PhotosToDelete { get; set; }
        public string? MainPhotoUrl { get; set; }

        [Required]
        [Display(Name = "Disponible Desde")]
        public DateTime AvailableFrom { get; set; } = new DateTime(DateTime.UtcNow.Year, 1, 1);

        [Required]
        [Display(Name = "Disponible Hasta")]
        public DateTime AvailableTo { get; set; } = new DateTime(2030, 12, 31);

        // Para mantener valores originales durante la edición
        public double LatitudeOriginal { get; set; }
        public double LongitudeOriginal { get; set; }
        public bool UbicacionModificada { get; set; }
    }
}
