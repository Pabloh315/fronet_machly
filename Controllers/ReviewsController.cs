using Machly.Web.Services;
using Machly.Web.ViewModels;
using Microsoft.AspNetCore.Mvc;
using System.Threading.Tasks;

namespace Machly.Web.Controllers
{
    public class ReviewsController : Controller
    {
        private readonly IApiClient _apiClient;

        public ReviewsController(IApiClient apiClient)
        {
            _apiClient = apiClient;
        }

        [HttpPost]
        public async Task<IActionResult> Create(string machineId, string bookingId, int rating, string comment)
        {
            if (HttpContext.Session.GetString("JWToken") == null) return RedirectToAction("Login", "Account");

            try
            {
                var reviewDto = new
                {
                    BookingId = bookingId,
                    Rating = rating,
                    Comment = comment
                };

                await _apiClient.PostAsync($"/api/machines/{machineId}/reviews", reviewDto);
            }
            catch { }
            
            return RedirectToAction("Details", "Machines", new { id = machineId });
        }
    }
}
