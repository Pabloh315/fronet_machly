using Machly.Web.Services;
using Machly.Web.ViewModels;
using Microsoft.AspNetCore.Mvc;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Linq;
using System.Net.Http;
using System.IO;
using Microsoft.AspNetCore.Http;

namespace Machly.Web.Controllers
{
    public class AdminUsersController : Controller
    {
        private readonly IApiClient _apiClient;

        public AdminUsersController(IApiClient apiClient)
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

        public async Task<IActionResult> Index(int? role, bool? verified, string search)
        {
            var auth = ValidateAdmin();
            if (auth != null) return auth;

            try
            {
                Console.WriteLine("[AdminUsersController.Index] Starting to fetch users...");
                
                // Verificar que el token esté presente
                var token = HttpContext.Session.GetString("JWToken");
                if (string.IsNullOrEmpty(token))
                {
                    Console.WriteLine("[AdminUsersController.Index] No token found, redirecting to login");
                    return RedirectToAction("Login", "Account");
                }
                
                Console.WriteLine($"[AdminUsersController.Index] Token found, attempting to fetch users from /api/admin/users");
                
                List<UserViewModel> users = null;
                try
                {
                    users = await _apiClient.GetAsync<List<UserViewModel>>("/api/admin/users");
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[AdminUsersController.Index] Error fetching from /api/admin/users: {ex.Message}");
                    // Intentar con endpoint alternativo
                    try
                    {
                        Console.WriteLine($"[AdminUsersController.Index] Trying alternative endpoint /api/users");
                        users = await _apiClient.GetAsync<List<UserViewModel>>("/api/users");
                    }
                    catch (Exception ex2)
                    {
                        Console.WriteLine($"[AdminUsersController.Index] Error fetching from /api/users: {ex2.Message}");
                        throw;
                    }
                }
                
                Console.WriteLine($"[AdminUsersController.Index] Users received: {(users != null ? users.Count : 0)}");
                
                if (users == null)
                {
                    Console.WriteLine("[AdminUsersController.Index] Users list is null, using empty list");
                    users = new List<UserViewModel>();
                }
                else
                {
                    Console.WriteLine($"[AdminUsersController.Index] Processing {users.Count} users");
                    
                    // Apply Filters
                    if (role.HasValue)
                    {
                        // Convert role int to string for comparison
                        string roleString = role.Value switch
                        {
                            0 => "Admin",
                            1 => "Provider",
                            2 => "Renter",
                            _ => role.Value.ToString()
                        };
                        var beforeCount = users.Count;
                        users = users.Where(u => u.Role == roleString || u.Role == role.Value.ToString()).ToList();
                        Console.WriteLine($"[AdminUsersController.Index] Filtered by role {role.Value}: {beforeCount} -> {users.Count}");
                    }

                    if (verified.HasValue)
                    {
                        var beforeCount = users.Count;
                        users = users.Where(u => u.Verified == verified.Value).ToList();
                        Console.WriteLine($"[AdminUsersController.Index] Filtered by verified {verified.Value}: {beforeCount} -> {users.Count}");
                    }

                    if (!string.IsNullOrEmpty(search))
                    {
                        search = search.ToLower();
                        var beforeCount = users.Count;
                        users = users.Where(u => 
                            (u.Name != null && u.Name.ToLower().Contains(search)) || 
                            (u.Email != null && u.Email.ToLower().Contains(search))
                        ).ToList();
                        Console.WriteLine($"[AdminUsersController.Index] Filtered by search '{search}': {beforeCount} -> {users.Count}");
                    }
                }

                // Pass filters to View for UI state
                ViewBag.CurrentRole = role;
                ViewBag.CurrentVerified = verified;
                ViewBag.CurrentSearch = search;

                Console.WriteLine($"[AdminUsersController.Index] Returning view with {users.Count} users");
                return View(users);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[AdminUsersController.Index] Exception occurred: {ex.Message}");
                Console.WriteLine($"[AdminUsersController.Index] StackTrace: {ex.StackTrace}");
                TempData["ErrorMessage"] = $"Error al cargar usuarios: {ex.Message}";
                return View(new List<UserViewModel>());
            }
        }

        public async Task<IActionResult> Details(string id)
        {
            var auth = ValidateAdmin();
            if (auth != null) return auth;

            try
            {
                var user = await _apiClient.GetAsync<UserViewModel>($"/api/admin/users/{id}");
                if (user == null) return NotFound();
                return View(user);
            }
            catch
            {
                return RedirectToAction(nameof(Index));
            }
        }

        [HttpGet]
        public async Task<IActionResult> Edit(string id)
        {
            var auth = ValidateAdmin();
            if (auth != null) return auth;

            try
            {
                var user = await _apiClient.GetAsync<UserViewModel>($"/api/admin/users/{id}");
                if (user == null)
                {
                    TempData["ErrorMessage"] = "Usuario no encontrado.";
                    return RedirectToAction(nameof(Index));
                }

                // Convertir Role de string a int para EditUserViewModel
                int roleInt = user.Role switch
                {
                    "Admin" or "0" => 0,
                    "Provider" or "1" => 1,
                    "Renter" or "2" => 2,
                    _ => int.TryParse(user.Role, out var parsed) ? parsed : 2 // Default a Renter si no se puede parsear
                };

                var editModel = new EditUserViewModel
                {
                    Id = user.Id ?? string.Empty,
                    Name = user.Name ?? string.Empty,
                    Lastname = user.Lastname ?? string.Empty,
                    Email = user.Email ?? string.Empty,
                    Phone = user.Phone,
                    Role = roleInt,
                    Verified = user.Verified,
                    PhotoUrl = user.PhotoUrl
                };

                return View(editModel);
            }
            catch (HttpRequestException ex)
            {
                TempData["ErrorMessage"] = $"Error al cargar el usuario: {ex.Message}";
                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex)
            {
                TempData["ErrorMessage"] = $"Error inesperado: {ex.Message}";
                return RedirectToAction(nameof(Index));
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(EditUserViewModel model)
        {
            var auth = ValidateAdmin();
            if (auth != null) return auth;

            if (!ModelState.IsValid)
            {
                return View(model);
            }

            try
            {
                // Actualizar información básica del usuario
                // El endpoint /api/admin/users/{id} permite actualizar: name, lastname, email, phone, role, verified
                var updateData = new
                {
                    name = model.Name ?? string.Empty,
                    lastname = model.Lastname ?? string.Empty,
                    email = model.Email ?? string.Empty,
                    phone = model.Phone ?? string.Empty,
                    role = model.Role,
                    verified = model.Verified
                };

                await _apiClient.PutAsync($"/api/admin/users/{model.Id}", updateData);

                // Si hay una foto nueva, subirla
                if (model.Photo != null && model.Photo.Length > 0)
                {
                    using (var content = new MultipartFormDataContent())
                    {
                        var fileContent = new StreamContent(model.Photo.OpenReadStream());
                        fileContent.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(model.Photo.ContentType);
                        content.Add(fileContent, "photo", model.Photo.FileName);
                        
                        await _apiClient.PostMultipartAsync<string>($"/api/users/{model.Id}/photo", content);
                    }
                }

                TempData["SuccessMessage"] = "Usuario actualizado exitosamente.";
                return RedirectToAction(nameof(Details), new { id = model.Id });
            }
            catch (HttpRequestException ex)
            {
                var errorMessage = "Error al actualizar el usuario.";
                if (ex.Message.Contains("404"))
                {
                    errorMessage = "Usuario no encontrado.";
                }
                else if (ex.Message.Contains("403") || ex.Message.Contains("Forbidden"))
                {
                    errorMessage = "No tienes permisos para realizar esta acción.";
                }
                else if (ex.Message.Contains("401") || ex.Message.Contains("Unauthorized"))
                {
                    errorMessage = "Tu sesión ha expirado. Por favor, inicia sesión nuevamente.";
                    return RedirectToAction("Login", "Account");
                }
                else
                {
                    errorMessage = $"Error: {ex.Message}";
                }
                
                TempData["ErrorMessage"] = errorMessage;
                ModelState.AddModelError(string.Empty, errorMessage);
                return View(model);
            }
            catch (Exception ex)
            {
                TempData["ErrorMessage"] = $"Error al actualizar el usuario: {ex.Message}";
                ModelState.AddModelError(string.Empty, $"Error: {ex.Message}");
                return View(model);
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Verify(string id, [FromForm] bool verified)
        {
            var auth = ValidateAdmin();
            if (auth != null) return auth;

            try
            {
                // El endpoint espera { "verified": true/false } en camelCase
                await _apiClient.PutAsync($"/api/admin/users/{id}/verify", new { verified = verified });
                TempData["SuccessMessage"] = verified ? "Usuario verificado exitosamente." : "Verificación revocada exitosamente.";
                return RedirectToAction(nameof(Details), new { id });
            }
            catch (HttpRequestException ex)
            {
                // Capturar el error específico de la API
                var errorMessage = "Error al actualizar el estado de verificación del usuario.";
                if (ex.Message.Contains("404"))
                {
                    errorMessage = "Usuario no encontrado.";
                }
                else if (ex.Message.Contains("403") || ex.Message.Contains("Forbidden"))
                {
                    errorMessage = "No tienes permisos para realizar esta acción.";
                }
                else if (ex.Message.Contains("401") || ex.Message.Contains("Unauthorized"))
                {
                    errorMessage = "Tu sesión ha expirado. Por favor, inicia sesión nuevamente.";
                    return RedirectToAction("Login", "Account");
                }
                else
                {
                    // Mostrar el mensaje de error completo para debugging
                    errorMessage = $"Error: {ex.Message}";
                }
                
                TempData["ErrorMessage"] = errorMessage;
                return RedirectToAction(nameof(Details), new { id });
            }
            catch (Exception ex)
            {
                TempData["ErrorMessage"] = $"Error al actualizar el estado de verificación: {ex.Message}";
                return RedirectToAction(nameof(Details), new { id });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ChangeRole(string id, [FromForm] int role)
        {
            var auth = ValidateAdmin();
            if (auth != null) return auth;

            try
            {
                // Validar que el rol sea válido (0=ADMIN, 1=PROVIDER, 2=RENTER)
                if (role < 0 || role > 2)
                {
                    TempData["ErrorMessage"] = "Rol inválido. Los roles válidos son: 0 (Admin), 1 (Provider), 2 (Renter).";
                    return RedirectToAction(nameof(Details), new { id });
                }

                // Usar el endpoint /api/admin/users/{id}/role para cambiar el rol del usuario
                // Este endpoint solo puede ser usado por ADMIN y permite cambiar a cualquier rol
                await _apiClient.PutAsync($"/api/admin/users/{id}/role", new { role = role });
                
                string roleName = role switch
                {
                    0 => "Administrador",
                    1 => "Proveedor",
                    2 => "Arrendador",
                    _ => "Desconocido"
                };
                
                TempData["SuccessMessage"] = $"Rol del usuario actualizado exitosamente a: {roleName}.";
                return RedirectToAction(nameof(Details), new { id });
            }
            catch (Exception ex)
            {
                TempData["ErrorMessage"] = $"Error al actualizar el rol del usuario: {ex.Message}";
                return RedirectToAction(nameof(Details), new { id });
            }
        }

        public async Task<IActionResult> Delete(string id)
        {
            var auth = ValidateAdmin();
            if (auth != null) return auth;

            try
            {
                await _apiClient.DeleteAsync($"/api/admin/users/{id}");
            }
            catch { }
            return RedirectToAction(nameof(Index));
        }
    }
}
