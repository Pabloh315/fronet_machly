using Machly.Web.Services;
using Machly.Web.ViewModels;
using Microsoft.AspNetCore.Mvc;
using System.Net.Http;
using System.Text.Json;

namespace Machly.Web.Controllers
{
    public class AccountController : Controller
    {
        private readonly IApiClient _apiClient;

        public AccountController(IApiClient apiClient)
        {
            _apiClient = apiClient;
        }

        [HttpGet]
        public IActionResult Login()
        {
            return View();
        }

        [HttpPost]
        public async Task<IActionResult> Login(LoginViewModel model)
        {
            if (!ModelState.IsValid)
                return View(model);

            try
            {
                // API expects { "email": "...", "password": "..." } (camelCase)
                // Returns { "token": "...", "userId": "...", "name": "...", "email": "...", "role": 2, "verified": false, "photoUrl": null }
                
                var response = await _apiClient.PostAsync<JsonElement>("/api/Auth/login", new { email = model.Email, password = model.Password });
                
                if (response.TryGetProperty("token", out var tokenElement) && tokenElement.ValueKind == JsonValueKind.String)
                {
                    var token = tokenElement.GetString();
                    if (token != null) HttpContext.Session.SetString("JWToken", token);

                    if (response.TryGetProperty("userId", out var idElement))
                        HttpContext.Session.SetString("UserId", idElement.GetString() ?? "");

                    if (response.TryGetProperty("email", out var emailElement))
                        HttpContext.Session.SetString("UserEmail", emailElement.GetString() ?? "");
                    
                    if (response.TryGetProperty("name", out var nameElement))
                        HttpContext.Session.SetString("UserName", nameElement.GetString() ?? "");

                    if (response.TryGetProperty("role", out var roleElement))
                    {
                        int roleInt = 2; // Default Renter

                        if (roleElement.ValueKind == JsonValueKind.Number)
                        {
                            roleInt = roleElement.GetInt32();
                        }
                        else if (roleElement.ValueKind == JsonValueKind.String)
                        {
                            // Fallback for string response, strictly mapped
                            var roleStr = roleElement.GetString();
                            if (roleStr == "ADMIN") roleInt = 0;
                            else if (roleStr == "PROVIDER") roleInt = 1;
                            else roleInt = 2;
                        }

                        HttpContext.Session.SetInt32("UserRole", roleInt);
                        if (roleInt == 0) HttpContext.Session.SetString("IsAdmin", "True");
                    }

                    if (response.TryGetProperty("verified", out var verifiedElement))
                         HttpContext.Session.SetString("IsVerified", verifiedElement.GetBoolean().ToString());

                    // Redirect based on role or default
                    if (HttpContext.Session.GetString("IsAdmin") == "True")
                        return RedirectToAction("Dashboard", "Admin");

                    return RedirectToAction("Index", "Machines");
                }
                
                ModelState.AddModelError(string.Empty, "Respuesta inválida del servidor.");
            }
            catch (HttpRequestException ex)
            {
                // Mostrar el error específico de la API si está disponible
                var errorMessage = "Credenciales inválidas o error en el servidor.";
                if (ex.Message.Contains("401") || ex.Message.Contains("Unauthorized"))
                {
                    errorMessage = "Credenciales inválidas. Verifica tu email y contraseña.";
                }
                else if (ex.Message.Contains("403") || ex.Message.Contains("Forbidden"))
                {
                    errorMessage = "No tienes permisos para acceder. Contacta al administrador.";
                }
                ModelState.AddModelError(string.Empty, errorMessage);
            }
            catch (Exception ex)
            {
                // Log del error completo para debugging
                ModelState.AddModelError(string.Empty, $"Error al iniciar sesión: {ex.Message}");
            }

            return View(model);
        }

        [HttpGet]
        public IActionResult Register()
        {
            return View();
        }

        [HttpPost]
        public async Task<IActionResult> Register(RegisterViewModel model)
        {
            if (!ModelState.IsValid)
                return View(model);

            try
            {
                // API expects RegisterRequestDto: name, lastname, email, password, phone, role (camelCase)
                // Verified is always false for new users - only Admin can verify
                var registerData = new 
                {
                    name = model.Name,
                    lastname = model.Lastname,
                    email = model.Email,
                    password = model.Password,
                    phone = model.Phone,
                    role = 2, // Always RENTER (int)
                    verified = false // Always PENDIENTE - Admin must verify
                };

                await _apiClient.PostAsync("/api/Auth/register", registerData);
                return RedirectToAction("Login");
            }
            catch (Exception)
            {
                ModelState.AddModelError(string.Empty, "Error al registrarse. Verifique los datos.");
            }

            return View(model);
        }

        [HttpGet]
        public IActionResult AccessDenied()
        {
            return View();
        }

        public IActionResult Logout()
        {
            HttpContext.Session.Clear();
            return RedirectToAction("Index", "Home");
        }
    }
}
