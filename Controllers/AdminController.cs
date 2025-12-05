using Machly.Web.Services;
using Machly.Web.ViewModels;
using Microsoft.AspNetCore.Mvc;
using System.Threading.Tasks;
using System.Linq;

namespace Machly.Web.Controllers
{
    public class AdminController : Controller
    {
        private readonly IApiClient _apiClient;

        public AdminController(IApiClient apiClient)
        {
            _apiClient = apiClient;
        }

        private IActionResult? ValidateAdmin()
        {
            if (HttpContext.Session.GetString("JWToken") == null)
                return RedirectToAction("Login", "Account");
            
            if (HttpContext.Session.GetString("IsAdmin") != "True")
                return RedirectToAction("AccessDenied", "Account");
                
            return null;
        }

        public async Task<IActionResult> Dashboard()
        {
            var auth = ValidateAdmin();
            if (auth != null) return auth;

            var model = new DashboardViewModel { Stats = new AdminStatsViewModel() };

            try
            {
                // 1. Fetch Stats
                model.Stats = await _apiClient.GetAsync<AdminStatsViewModel>("/api/admin/stats") ?? new AdminStatsViewModel();

                // 2. Fetch Machines for Categories Chart
                var machines = await _apiClient.GetAsync<List<MachineViewModel>>("/api/machines");
                if (machines != null)
                {
                    model.PopularCategories = machines
                        .GroupBy(m => m.Category)
                        .Select(g => new CategoryChartData { Category = g.Key, Count = g.Count() })
                        .OrderByDescending(x => x.Count)
                        .ToList();
                }

                // 3. Fetch Bookings for Top Machines Table
                var bookings = await _apiClient.GetAsync<List<BookingViewModel>>("/api/admin/bookings");
                if (bookings != null)
                {
                    model.TopBookedMachines = bookings
                        .GroupBy(b => b.MachineTitle)
                        .Select(g => new TopMachineData 
                        { 
                            Title = g.Key, 
                            BookingsCount = g.Count(), 
                            Revenue = g.Sum(b => b.TotalPrice) 
                        })
                        .OrderByDescending(x => x.BookingsCount)
                        .Take(5)
                        .ToList();
                }
            }
            catch
            {
                // Fail gracefully
                model.Stats = new AdminStatsViewModel();
            }

            return View(model);
        }

        [HttpGet]
        public async Task<IActionResult> GetStats()
        {
            if (HttpContext.Session.GetString("IsAdmin") != "True") return Unauthorized();
            try
            {
                var stats = await _apiClient.GetAsync<AdminStatsViewModel>("/api/admin/stats");
                return Json(stats);
            }
            catch
            {
                return Json(new AdminStatsViewModel());
            }
        }
    }
}
