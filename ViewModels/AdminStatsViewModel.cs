namespace Machly.Web.ViewModels
{
    public class AdminStatsViewModel
    {
        public int TotalUsers { get; set; }
        public int TotalProviders { get; set; }
        public int TotalRenters { get; set; }
        public int TotalMachines { get; set; }
        public int TotalBookings { get; set; }
        public int ActiveBookings { get; set; } // Added for dashboard
        public int PendingVerifications { get; set; }
        public decimal TotalRevenue { get; set; }
    }
}
