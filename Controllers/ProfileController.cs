using Machly.Web.Services;
using Machly.Web.ViewModels;
using Microsoft.AspNetCore.Mvc;
using System.Threading.Tasks;

namespace Machly.Web.Controllers
{
    public class ProfileController : Controller
    {
        private readonly IApiClient _apiClient;

        public ProfileController(IApiClient apiClient)
        {
            _apiClient = apiClient;
        }

        public async Task<IActionResult> Index()
        {
            if (HttpContext.Session.GetString("JWToken") == null) return RedirectToAction("Login", "Account");

            try
            {
                // Get User ID from session (assuming it's stored as "UserId")
                // If not stored, we might need to store it in Login
                var userId = HttpContext.Session.GetString("UserId");
                if (string.IsNullOrEmpty(userId)) return RedirectToAction("Login", "Account");

                var profile = await _apiClient.GetAsync<ProfileViewModel>($"/api/users/{userId}");
                return View(profile);
            }
            catch
            {
                return RedirectToAction("Login", "Account");
            }
        }

        [HttpPost]
        public async Task<IActionResult> Update(ProfileViewModel model)
        {
            if (HttpContext.Session.GetString("JWToken") == null) return RedirectToAction("Login", "Account");

            try
            {
                var userId = HttpContext.Session.GetString("UserId");
                if (string.IsNullOrEmpty(userId)) return RedirectToAction("Login", "Account");

                // UpdateUserDto: Name, Lastname, Phone
                var updateDto = new 
                {
                    Name = model.Name ?? string.Empty,
                    Lastname = model.Lastname ?? string.Empty,
                    Phone = model.Phone ?? string.Empty
                };

                await _apiClient.PutAsync($"/api/users/{userId}", updateDto);

                // Upload photo if any
                if (model.Photo != null)
                {
                    using (var content = new MultipartFormDataContent())
                    {
                        var fileContent = new StreamContent(model.Photo.OpenReadStream());
                        fileContent.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(model.Photo.ContentType);
                        content.Add(fileContent, "photo", model.Photo.FileName);
                        
                        await _apiClient.PostMultipartAsync<string>($"/api/users/{userId}/photo", content);
                    }
                }

                TempData["SuccessMessage"] = "Perfil actualizado correctamente.";
            }
            catch
            {
                TempData["ErrorMessage"] = "Error al actualizar perfil.";
            }
            return RedirectToAction(nameof(Index));
        }
    }
}
