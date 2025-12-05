using System.Collections.Generic;

namespace Machly.Web.ViewModels
{
    public class DashboardViewModel
    {
        public required AdminStatsViewModel Stats { get; set; } = new AdminStatsViewModel();
        public List<CategoryChartData> PopularCategories { get; set; } = new List<CategoryChartData>();
        public List<TopMachineData> TopBookedMachines { get; set; } = new List<TopMachineData>();
    }

    public class CategoryChartData
    {
        public required string Category { get; set; } = string.Empty;
        public int Count { get; set; }
    }

    public class TopMachineData
    {
        public required string Title { get; set; } = string.Empty;
        public int BookingsCount { get; set; }
        public decimal Revenue { get; set; }
    }
}
