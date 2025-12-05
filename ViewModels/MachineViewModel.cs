using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;

namespace Machly.Web.ViewModels
{
    public class MachineViewModel
    {
        public required string Id { get; set; } = string.Empty;
        public required string ProviderId { get; set; } = string.Empty;
        public required string ProviderName { get; set; } = string.Empty;
        public required string Title { get; set; } = string.Empty;
        public required string Description { get; set; } = string.Empty;
        
        [System.Text.Json.Serialization.JsonConverter(typeof(Machly.Web.Services.CategoryIntToStringConverter))]
        public required string Category { get; set; } = string.Empty; // Enum string (convertido de int)
        public required CategoryDataViewModel CategoryData { get; set; } = new CategoryDataViewModel();
        public required List<string> Photos { get; set; } = new List<string>();
        public required LocationViewModel Location { get; set; } = new LocationViewModel();
        public double Rating { get; set; }
        public int ReviewsCount { get; set; }
        public bool IsActive { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime AvailableFrom { get; set; }
        public DateTime AvailableTo { get; set; }

        // Computed
        public decimal PricePerDay => CategoryData?.TarifaBase ?? 0;

        public List<ReviewViewModel> Reviews { get; set; } = new List<ReviewViewModel>();
    }

    public class CategoryDataViewModel
    {
        public double? Hectareas { get; set; }
        public double? Toneladas { get; set; }
        public double? Kilometros { get; set; }
        
        [Required]
        [Range(0.01, 1000000, ErrorMessage = "La tarifa base debe estar entre 0.01 y 1,000,000.")]
        public decimal TarifaBase { get; set; }
        
        public decimal? TarifaOperador { get; set; }
        public bool WithOperator { get; set; }
    }

    public class LocationViewModel
    {
        [ConditionalRange(-90, 90, ErrorMessage = "Latitud inválida.")]
        public double Latitude { get; set; }

        [ConditionalRange(-180, 180, ErrorMessage = "Longitud inválida.")]
        public double Longitude { get; set; }
    }

    public class ReviewViewModel
    {
        public required string Id { get; set; } = string.Empty;
        public required string RenterName { get; set; } = string.Empty;
        public required string RenterPhoto { get; set; } = string.Empty;
        public int Rating { get; set; }
        public required string Comment { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
    }
}
