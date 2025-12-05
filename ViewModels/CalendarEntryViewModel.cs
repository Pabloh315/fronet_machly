using System;

namespace Machly.Web.ViewModels
{
    public class CalendarEntryViewModel
    {
        public string? Id { get; set; }
        public DateTime Start { get; set; }
        public DateTime End { get; set; }
        public string? Status { get; set; }
        public string? BookingId { get; set; }
    }
}

