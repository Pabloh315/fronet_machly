using System;
using Machly.Web.Enums;

namespace Machly.Web.ViewModels
{
    public class BookingViewModel
    {
        public required string Id { get; set; } = string.Empty;
        public required string MachineId { get; set; } = string.Empty;
        public required string MachineTitle { get; set; } = string.Empty;
        public required string MachinePhoto { get; set; } = string.Empty;
        public required string RenterId { get; set; } = string.Empty;
        public required string RenterName { get; set; } = string.Empty;
        public required string ProviderId { get; set; } = string.Empty;
        public required string ProviderName { get; set; } = string.Empty;
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
        public int Status { get; set; } // Enum int: 0=Pending, 1=Confirmed, 2=Canceled, 3=Finished
        public decimal TotalPrice { get; set; }
        public DateTime CreatedAt { get; set; }
        
        public CheckDataViewModel? CheckIn { get; set; }
        public CheckDataViewModel? CheckOut { get; set; }

        // Helper properties
        public string StartDateFormatted => StartDate.ToShortDateString();
        public string EndDateFormatted => EndDate.ToShortDateString();
        public string StatusText => ((BookingStatus)Status).ToString();
        public int Days => (EndDate - StartDate).Days + 1;
        
        // Backward compatibility
        public DateTime Start { get => StartDate; set => StartDate = value; }
        public DateTime End { get => EndDate; set => EndDate = value; }
        public string StatusString { get => StatusText; set => Status = int.TryParse(value, out var s) ? s : (int)Enum.Parse<BookingStatus>(value, true); }
    }

    public class CheckDataViewModel
    {
        public List<string> Photos { get; set; } = new List<string>();
        public DateTime Timestamp { get; set; }
        public string? Notes { get; set; }
    }

    public class CreateBookingViewModel
    {
        public required string MachineId { get; set; } = string.Empty;
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
        public int? Quantity { get; set; }
        
        // Backward compatibility
        public DateTime Start { get => StartDate; set => StartDate = value; }
        public DateTime End { get => EndDate; set => EndDate = value; }
    }

    public class ReservationDto
    {
        public required string Id { get; set; } = string.Empty;
        public required string MachineId { get; set; } = string.Empty;
        public required string UserId { get; set; } = string.Empty;
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
        public int Status { get; set; }
        public decimal TotalPrice { get; set; }
        public DateTime CreatedAt { get; set; }
    }

    public class CreateReservationDto
    {
        public required string MachineId { get; set; } = string.Empty;
        public required string UserId { get; set; } = string.Empty;
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
    }
}
