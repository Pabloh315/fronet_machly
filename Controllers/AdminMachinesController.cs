using Machly.Web.Services;
using Machly.Web.ViewModels;
using Machly.Web.Enums;
using Microsoft.AspNetCore.Mvc;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Linq;
using System;
using System.Net.Http;
using System.IO;

namespace Machly.Web.Controllers
{
    public class AdminMachinesController : Controller
    {
        private readonly IApiClient _apiClient;

        public AdminMachinesController(IApiClient apiClient)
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

        private async Task EnrichMachinesWithProviderNames(List<MachineViewModel> machines)
        {
            if (machines == null || !machines.Any()) return;

            // Primero, establecer un valor por defecto para todas las máquinas sin providerName
            foreach (var machine in machines)
            {
                if (string.IsNullOrEmpty(machine.ProviderName) && !string.IsNullOrEmpty(machine.ProviderId))
                {
                    machine.ProviderName = "Proveedor"; // Valor por defecto
                }
            }

            // Intentar enriquecer con nombres reales
            var uniqueProviderIds = machines
                .Where(m => (string.IsNullOrEmpty(m.ProviderName) || m.ProviderName == "Proveedor") 
                    && !string.IsNullOrEmpty(m.ProviderId))
                .Select(m => m.ProviderId)
                .Distinct()
                .ToList();

            if (!uniqueProviderIds.Any()) return;

            var providerCache = new Dictionary<string, string>();

            // Procesar cada proveedor individualmente con manejo de errores robusto
            foreach (var providerId in uniqueProviderIds)
            {
                try
                {
                    var user = await _apiClient.GetAsync<UserViewModel>($"/api/users/{providerId}");
                    if (user != null && !string.IsNullOrEmpty(user.Name))
                    {
                        providerCache[providerId] = $"{user.Name} {user.Lastname}".Trim();
                    }
                }
                catch
                {
                    // Fallar silenciosamente - ya tenemos el valor por defecto "Proveedor"
                    // No agregar al cache, se mantendrá el valor por defecto
                }
            }

            // Actualizar solo las que se pudieron obtener
            foreach (var machine in machines)
            {
                if ((string.IsNullOrEmpty(machine.ProviderName) || machine.ProviderName == "Proveedor") 
                    && !string.IsNullOrEmpty(machine.ProviderId))
                {
                    if (providerCache.TryGetValue(machine.ProviderId, out var providerName))
                    {
                        machine.ProviderName = providerName;
                    }
                }
            }
        }

        public async Task<IActionResult> Index(int? category, string? providerId)
        {
            var auth = ValidateAdmin();
            if (auth != null) return auth;

            try
            {
                // Primero, obtener TODAS las máquinas para cargar todas las categorías disponibles
                List<MachineViewModel> allMachines = new List<MachineViewModel>();
                try
                {
                    allMachines = await _apiClient.GetAsync<List<MachineViewModel>>("/api/machines") ?? new List<MachineViewModel>();
                }
                catch
                {
                    allMachines = new List<MachineViewModel>();
                }

                // Crear lista de categorías con valores numéricos y nombres
                var categoryList = new List<(int Value, string Name)>();
                foreach (MachineCategory cat in Enum.GetValues(typeof(MachineCategory)))
                {
                    // El enum ahora coincide exactamente con los nombres esperados
                    var name = cat.ToString(); // "Servicios", "Semillas", "Caña"
                    categoryList.Add(((int)cat, name));
                }

                ViewBag.Categories = categoryList;

                // Ahora aplicar filtros si existen
                List<MachineViewModel> machines = allMachines;
                
                if (category.HasValue)
                {
                    // Convertir el valor numérico al nombre del enum para comparar
                    var categoryEnum = (MachineCategory)category.Value;
                    var categoryName = categoryEnum.ToString();
                    var categoryNumber = category.Value.ToString();
                    
                    // Comparar tanto con el nombre del enum (CANE, SERVICES, SEEDS) como con el número (0, 1, 2)
                    machines = machines.Where(m => 
                        m.Category == categoryName || 
                        m.Category == categoryNumber ||
                        m.Category.Equals(categoryName, StringComparison.OrdinalIgnoreCase)
                    ).ToList();
                }
                
                if (!string.IsNullOrEmpty(providerId))
                {
                    machines = machines.Where(m => m.ProviderId == providerId).ToList();
                }
                
                // Enrich with provider names (con manejo robusto de errores)
                if (machines != null && machines.Any())
                {
                    try
                    {
                        await EnrichMachinesWithProviderNames(machines);
                    }
                    catch
                    {
                        // Si falla el enriquecimiento, las máquinas ya tienen valores por defecto
                        // Continuar mostrando las máquinas
                    }
                }

                // Preserve filter values
                ViewBag.SelectedCategory = category;
                ViewBag.SelectedProviderId = providerId ?? "";

                return View(machines ?? new List<MachineViewModel>());
            }
            catch
            {
                var categoryList = new List<(int Value, string Name)>();
                foreach (MachineCategory cat in Enum.GetValues(typeof(MachineCategory)))
                {
                    // El enum ahora coincide exactamente con los nombres esperados
                    var name = cat.ToString(); // "Servicios", "Semillas", "Caña"
                    categoryList.Add(((int)cat, name));
                }
                ViewBag.Categories = categoryList;
                ViewBag.SelectedCategory = null;
                ViewBag.SelectedProviderId = "";
                return View(new List<MachineViewModel>());
            }
        }

        public async Task<IActionResult> Create()
        {
            var auth = ValidateAdmin();
            if (auth != null) return auth;

            try
            {
                // Obtener todos los proveedores para el selector
                var allUsers = await _apiClient.GetAsync<List<UserViewModel>>("/api/admin/users") ?? new List<UserViewModel>();
                var providers = allUsers.Where(u => u.Role == "Provider" || u.Role == "1").ToList(); // Role "Provider" o "1"
                
                ViewBag.Providers = providers;
                
                return View(new CreateMachineViewModel 
                { 
                    Title = string.Empty, 
                    Description = string.Empty, 
                    CategoryData = new CategoryDataViewModel(), 
                    Location = new LocationViewModel() 
                });
            }
            catch
            {
                ViewBag.Providers = new List<UserViewModel>();
                return View(new CreateMachineViewModel 
                { 
                    Title = string.Empty, 
                    Description = string.Empty, 
                    CategoryData = new CategoryDataViewModel(), 
                    Location = new LocationViewModel() 
                });
            }
        }

        [HttpPost]
        public async Task<IActionResult> Create(CreateMachineViewModel model, string? providerId)
        {
            var auth = ValidateAdmin();
            if (auth != null) return auth;

            // Validar que el modelo no sea null
            if (model == null)
            {
                ModelState.AddModelError("", "Los datos del formulario no son válidos.");
                try
                {
                    var allUsers = await _apiClient.GetAsync<List<UserViewModel>>("/api/admin/users") ?? new List<UserViewModel>();
                    ViewBag.Providers = allUsers.Where(u => u.Role == "Provider" || u.Role == "1").ToList();
                }
                catch
                {
                    ViewBag.Providers = new List<UserViewModel>();
                }
                return View(new CreateMachineViewModel 
                { 
                    Title = string.Empty, 
                    Description = string.Empty, 
                    CategoryData = new CategoryDataViewModel(), 
                    Location = new LocationViewModel() 
                });
            }

            // Validar que CategoryData esté inicializado
            if (model.CategoryData == null)
            {
                model.CategoryData = new CategoryDataViewModel();
            }

            // Validar que Location esté inicializado
            if (model.Location == null)
            {
                model.Location = new LocationViewModel();
            }

            // Validar que la ubicación esté seleccionada
            if (model.Location.Latitude == 0 && model.Location.Longitude == 0)
            {
                ModelState.AddModelError("Location.Latitude", "Debe seleccionar una ubicación en el mapa.");
            }

            if (!ModelState.IsValid)
            {
                // Recargar proveedores en caso de error
                try
                {
                    var allUsers = await _apiClient.GetAsync<List<UserViewModel>>("/api/admin/users") ?? new List<UserViewModel>();
                    ViewBag.Providers = allUsers.Where(u => u.Role == "Provider" || u.Role == "1").ToList();
                }
                catch
                {
                    ViewBag.Providers = new List<UserViewModel>();
                }
                return View(model);
            }

            try
            {
                // Si no se especifica providerId, usar el del admin (aunque normalmente debería especificarse)
                var selectedProviderId = providerId ?? HttpContext.Session.GetString("UserId") ?? "";

                // Validar y ajustar valores antes de enviar
                var title = model.Title?.Trim() ?? string.Empty;
                var description = model.Description?.Trim() ?? string.Empty;
                
                // Asegurar que Title tenga al menos 5 caracteres
                if (string.IsNullOrWhiteSpace(title) || title.Length < 5)
                {
                    ModelState.AddModelError("Title", "El título debe tener al menos 5 caracteres.");
                    try
                    {
                        var allUsers = await _apiClient.GetAsync<List<UserViewModel>>("/api/admin/users") ?? new List<UserViewModel>();
                        ViewBag.Providers = allUsers.Where(u => u.Role == "Provider" || u.Role == "1").ToList();
                    }
                    catch
                    {
                        ViewBag.Providers = new List<UserViewModel>();
                    }
                    return View(model);
                }
                
                // Asegurar que Description tenga al menos 10 caracteres
                if (string.IsNullOrWhiteSpace(description) || description.Length < 10)
                {
                    ModelState.AddModelError("Description", "La descripción debe tener al menos 10 caracteres.");
                    try
                    {
                        var allUsers = await _apiClient.GetAsync<List<UserViewModel>>("/api/admin/users") ?? new List<UserViewModel>();
                        ViewBag.Providers = allUsers.Where(u => u.Role == "Provider" || u.Role == "1").ToList();
                    }
                    catch
                    {
                        ViewBag.Providers = new List<UserViewModel>();
                    }
                    return View(model);
                }
                
                // Validar y ajustar TarifaBase (debe estar entre 0.01 y 1000000)
                var tarifaBase = model.CategoryData.TarifaBase;
                if (tarifaBase <= 0m)
                {
                    tarifaBase = 0.01m;
                }
                else if (tarifaBase > 1000000m)
                {
                    tarifaBase = 1000000m;
                }
                
                // Asegurar que TarifaBase esté en el rango válido
                if (tarifaBase < 0.01m || tarifaBase > 1000000m)
                {
                    ModelState.AddModelError("CategoryData.TarifaBase", "La tarifa base debe estar entre 0.01 y 1,000,000.");
                    try
                    {
                        var allUsers = await _apiClient.GetAsync<List<UserViewModel>>("/api/admin/users") ?? new List<UserViewModel>();
                        ViewBag.Providers = allUsers.Where(u => u.Role == "Provider" || u.Role == "1").ToList();
                    }
                    catch
                    {
                        ViewBag.Providers = new List<UserViewModel>();
                    }
                    return View(model);
                }
                
                // Validar que Category sea un string válido
                if (string.IsNullOrWhiteSpace(model.Category))
                {
                    ModelState.AddModelError("Category", "Debe seleccionar una categoría.");
                    try
                    {
                        var allUsers = await _apiClient.GetAsync<List<UserViewModel>>("/api/admin/users") ?? new List<UserViewModel>();
                        ViewBag.Providers = allUsers.Where(u => u.Role == "Provider" || u.Role == "1").ToList();
                    }
                    catch
                    {
                        ViewBag.Providers = new List<UserViewModel>();
                    }
                    return View(model);
                }
                
                // Asegurar que Category sea uno de los valores válidos
                // Asegurar que Category sea uno de los valores válidos (números o strings)
                var validCategories = new[] { "0", "1", "2", "Servicios", "Semillas", "Caña" };
                if (!validCategories.Contains(model.Category))
                {
                    ModelState.AddModelError("Category", "La categoría seleccionada no es válida.");
                    try
                    {
                        var allUsers = await _apiClient.GetAsync<List<UserViewModel>>("/api/admin/users") ?? new List<UserViewModel>();
                        ViewBag.Providers = allUsers.Where(u => u.Role == "Provider" || u.Role == "1").ToList();
                    }
                    catch
                    {
                        ViewBag.Providers = new List<UserViewModel>();
                    }
                    return View(model);
                }
                
                // Convertir Category a enum numérico (int)
                // La vista puede enviar "0", "1", "2" o "Servicios", "Semillas", "Caña"
                int categoryNumber;
                if (int.TryParse(model.Category, out var categoryInt))
                {
                    // Si viene como número, usarlo directamente
                    categoryNumber = categoryInt;
                }
                else
                {
                    // Si viene como string, parsearlo al enum y luego a int
                    var categoryEnum = Enum.Parse<Machly.Web.Enums.MachineCategory>(model.Category, ignoreCase: true);
                    categoryNumber = (int)categoryEnum;
                }

                // Map to CreateMachineDto - Estructura exacta requerida por la API (PascalCase)
                var createDto = new
                {
                    Title = title, // PascalCase - Ya validado y con Trim
                    Description = description, // PascalCase - Ya validado y con Trim, mínimo 10 caracteres
                    Category = categoryNumber, // ENUM NUMÉRICO (int): 0=Servicios, 1=Semillas, 2=Caña
                    CategoryData = new
                    {
                        Hectareas = model.CategoryData.Hectareas ?? 0,
                        Toneladas = model.CategoryData.Toneladas ?? 0,
                        Kilometros = model.CategoryData.Kilometros ?? 0,
                        TarifaBase = tarifaBase, // PascalCase - Ya validado entre 0.01 y 1000000
                        TarifaOperador = model.CategoryData.TarifaOperador ?? 0, // PascalCase
                        WithOperator = model.CategoryData.WithOperator
                    },
                    Location = new
                    {
                        Latitude = model.Location.Latitude,
                        Longitude = model.Location.Longitude
                    },
                    AvailableFrom = model.AvailableFrom.ToUniversalTime(), // Fecha de disponibilidad desde el modelo
                    AvailableTo = model.AvailableTo.ToUniversalTime(), // Fecha de disponibilidad hasta el modelo
                    ProviderId = selectedProviderId // PascalCase - Admin puede especificar el proveedor
                };

                // Payload directo sin wrapper "dto" - La API NO acepta el wrapper
                var payload = createDto;

                // Serializar con opciones que mantengan PascalCase
                var jsonOptions = new System.Text.Json.JsonSerializerOptions
                {
                    PropertyNamingPolicy = null, // Mantener PascalCase exacto
                    DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull, // Ignorar nulls
                    WriteIndented = true // Formato legible para debugging
                };
                
                var json = System.Text.Json.JsonSerializer.Serialize(payload, jsonOptions);
                
                // Logging del JSON final para verificación
                Console.WriteLine("FINAL JSON SENT: " + json);
                System.Diagnostics.Debug.WriteLine("FINAL JSON SENT →");
                System.Diagnostics.Debug.WriteLine(json);
                
                var jsonContent = new System.Net.Http.StringContent(json, System.Text.Encoding.UTF8, "application/json");
                
                // Usar HttpClient directamente para enviar con PascalCase
                var sessionToken = HttpContext.Session.GetString("JWToken");
                var configuration = HttpContext.RequestServices.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>();
                var baseAddress = configuration["ApiSettings:BaseUrl"];
                
                using (var httpClient = new System.Net.Http.HttpClient())
                {
                    if (!string.IsNullOrEmpty(baseAddress))
                    {
                        httpClient.BaseAddress = new Uri(baseAddress);
                    }
                    
                    if (!string.IsNullOrEmpty(sessionToken))
                    {
                        httpClient.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", sessionToken);
                    }
                    
                    var response = await httpClient.PostAsync("/api/admin/machines", jsonContent);
                    
                    // Manejo seguro de la respuesta - NO intentar deserializar
                    if (response.IsSuccessStatusCode)
                    {
                        // La máquina se creó exitosamente - NO intentar deserializar la respuesta
                        // La API puede devolver un formato diferente al esperado
                        // Simplemente continuar con éxito
                    }
                    else
                    {
                        // Error real de la API
                        var errorContent = await response.Content.ReadAsStringAsync();
                        throw new System.Net.Http.HttpRequestException($"API Error ({response.StatusCode}): {errorContent}");
                    }
                } // Cerrar bloque using del HttpClient
                
                // Nota: La subida de fotos se omite porque no podemos obtener el ID de la máquina
                // sin deserializar la respuesta, y la API no devuelve el formato esperado

                return RedirectToAction(nameof(Index));
            }
            catch
            {
                // Recargar proveedores en caso de error
                try
                {
                    var allUsers = await _apiClient.GetAsync<List<UserViewModel>>("/api/admin/users") ?? new List<UserViewModel>();
                    ViewBag.Providers = allUsers.Where(u => u.Role == "Provider" || u.Role == "1").ToList();
                }
                catch
                {
                    ViewBag.Providers = new List<UserViewModel>();
                }
                ModelState.AddModelError("", "Error al crear la máquina. Por favor, intenta nuevamente.");
                return View(model);
            }
        }

        [HttpPost]
        public async Task<IActionResult> Delete(string id)
        {
            var auth = ValidateAdmin();
            if (auth != null) return auth;

            try
            {
                await _apiClient.DeleteAsync($"/api/admin/machines/{id}");
                return Ok();
            }
            catch 
            {
                return BadRequest();
            }
        }

        public async Task<IActionResult> Edit(string id)
        {
            var auth = ValidateAdmin();
            if (auth != null) return auth;

            try
            {
                var token = HttpContext.Session.GetString("JWToken");
                if (string.IsNullOrEmpty(token))
                {
                    return RedirectToAction("Login", "Account");
                }

                var machine = await _apiClient.GetMachineByIdAsync(id, token);
                if (machine == null)
                {
                    TempData["Error"] = "No se pudo cargar la máquina.";
                    return RedirectToAction("Index");
                }

                // Convertir MachineViewModel a CreateMachineViewModel para la vista
                // Convertir Category de string a int para el select
                int categoryNumber;
                if (int.TryParse(machine.Category, out var categoryInt))
                {
                    categoryNumber = categoryInt;
                }
                else
                {
                    var categoryEnum = Enum.Parse<MachineCategory>(machine.Category, ignoreCase: true);
                    categoryNumber = (int)categoryEnum;
                }

                // Log para debugging de fotos
                Console.WriteLine($"[AdminMachinesController.Edit GET] Machine ID: {machine.Id}");
                Console.WriteLine($"[AdminMachinesController.Edit GET] Photos count: {machine.Photos?.Count ?? 0}");
                if (machine.Photos != null && machine.Photos.Any())
                {
                    foreach (var photo in machine.Photos)
                    {
                        Console.WriteLine($"[AdminMachinesController.Edit GET] Photo URL: {photo}");
                    }
                }
                else
                {
                    Console.WriteLine($"[AdminMachinesController.Edit GET] No photos found for machine {machine.Id}");
                }

                // Usar fechas REALES de la máquina (NO inventar valores)
                var model = new CreateMachineViewModel
                {
                    Id = machine.Id,
                    Title = machine.Title,
                    Description = machine.Description,
                    Category = categoryNumber.ToString(), // "0", "1", o "2" para el select
                    CategoryData = machine.CategoryData ?? new CategoryDataViewModel(),
                    Location = machine.Location ?? new LocationViewModel(),
                    ExistingPhotos = machine.Photos ?? new List<string>(), // Asignar fotos existentes
                    AvailableFrom = machine.AvailableFrom, // Fechas reales sin modificar
                    AvailableTo = machine.AvailableTo, // Fechas reales sin modificar
                    // Mantener ubicación original
                    LatitudeOriginal = machine.Location?.Latitude ?? 0,
                    LongitudeOriginal = machine.Location?.Longitude ?? 0,
                    UbicacionModificada = false
                };
                
                Console.WriteLine($"[AdminMachinesController.Edit GET] Model.ExistingPhotos count: {model.ExistingPhotos?.Count ?? 0}");

                // Cargar proveedores para el select
                try
                {
                    var allUsers = await _apiClient.GetAsync<List<UserViewModel>>("/api/admin/users") ?? new List<UserViewModel>();
                    ViewBag.Providers = allUsers.Where(u => u.Role == "Provider" || u.Role == "1").ToList();
                    ViewBag.SelectedProviderId = machine.ProviderId;
                }
                catch
                {
                    ViewBag.Providers = new List<UserViewModel>();
                }

                return View(model);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[AdminMachinesController.Edit] Exception: {ex.Message}");
                TempData["Error"] = "Error al cargar la máquina.";
                return RedirectToAction("Index");
            }
        }

        [HttpPost]
        public async Task<IActionResult> Edit(string id, CreateMachineViewModel model, string? providerId, string? PhotosToDelete, string? MainPhotoUrl)
        {
            var auth = ValidateAdmin();
            if (auth != null) return auth;

            try
            {
                var token = HttpContext.Session.GetString("JWToken");
                if (string.IsNullOrEmpty(token))
                {
                    return RedirectToAction("Login", "Account");
                }

                Console.WriteLine($"[AdminMachinesController.Edit POST] Starting edit for machine {id}");
                Console.WriteLine($"[AdminMachinesController.Edit POST] Model is null: {model == null}");
                if (model != null)
                {
                    Console.WriteLine($"[AdminMachinesController.Edit POST] Model.Title: {model.Title}");
                    Console.WriteLine($"[AdminMachinesController.Edit POST] Model.Description length: {model.Description?.Length ?? 0}");
                    Console.WriteLine($"[AdminMachinesController.Edit POST] Model.Category: {model.Category}");
                    Console.WriteLine($"[AdminMachinesController.Edit POST] Model.NewPhotos is null: {model.NewPhotos == null}");
                    if (model.NewPhotos != null)
                    {
                        Console.WriteLine($"[AdminMachinesController.Edit POST] Model.NewPhotos.Count: {model.NewPhotos.Count}");
                    }
                    Console.WriteLine($"[AdminMachinesController.Edit POST] Model.Location.Latitude: {model.Location?.Latitude ?? 0}");
                    Console.WriteLine($"[AdminMachinesController.Edit POST] Model.Location.Longitude: {model.Location?.Longitude ?? 0}");
                }

                // Validar que el modelo no sea null
                if (model == null)
                {
                    ModelState.AddModelError("", "Los datos del formulario no son válidos.");
                    try
                    {
                        var allUsers = await _apiClient.GetAsync<List<UserViewModel>>("/api/admin/users") ?? new List<UserViewModel>();
                        ViewBag.Providers = allUsers.Where(u => u.Role == "Provider" || u.Role == "1").ToList();
                    }
                    catch
                    {
                        ViewBag.Providers = new List<UserViewModel>();
                    }
                    // Recargar máquina para mantener fotos existentes
                    try
                    {
                        var machine = await _apiClient.GetMachineByIdAsync(id, token);
                        if (machine != null)
                        {
                            model = new CreateMachineViewModel
                            {
                                Id = id,
                                Title = machine.Title,
                                Description = machine.Description,
                                Category = machine.Category,
                                CategoryData = machine.CategoryData ?? new CategoryDataViewModel(),
                                Location = machine.Location ?? new LocationViewModel(),
                                ExistingPhotos = machine.Photos ?? new List<string>()
                            };
                        }
                    }
                    catch { }
                    return View(model ?? new CreateMachineViewModel 
                    { 
                        Id = id,
                        Title = string.Empty, 
                        Description = string.Empty, 
                        CategoryData = new CategoryDataViewModel(), 
                        Location = new LocationViewModel() 
                    });
                }

                // Validar que CategoryData esté inicializado
                if (model.CategoryData == null)
                {
                    model.CategoryData = new CategoryDataViewModel();
                }

                // Validar que Location esté inicializado
                if (model.Location == null)
                {
                    model.Location = new LocationViewModel();
                }

                // Validar y ajustar valores antes de enviar
                var title = model.Title?.Trim() ?? string.Empty;
                var description = model.Description?.Trim() ?? string.Empty;
                
                // Asegurar que Title tenga al menos 5 caracteres
                if (string.IsNullOrWhiteSpace(title) || title.Length < 5)
                {
                    ModelState.AddModelError("Title", "El título debe tener al menos 5 caracteres.");
                    try
                    {
                        var allUsers = await _apiClient.GetAsync<List<UserViewModel>>("/api/admin/users") ?? new List<UserViewModel>();
                        ViewBag.Providers = allUsers.Where(u => u.Role == "Provider" || u.Role == "1").ToList();
                    }
                    catch
                    {
                        ViewBag.Providers = new List<UserViewModel>();
                    }
                    return View(model);
                }
                
                // Asegurar que Description tenga al menos 10 caracteres
                if (string.IsNullOrWhiteSpace(description) || description.Length < 10)
                {
                    ModelState.AddModelError("Description", "La descripción debe tener al menos 10 caracteres.");
                    try
                    {
                        var allUsers = await _apiClient.GetAsync<List<UserViewModel>>("/api/admin/users") ?? new List<UserViewModel>();
                        ViewBag.Providers = allUsers.Where(u => u.Role == "Provider" || u.Role == "1").ToList();
                    }
                    catch
                    {
                        ViewBag.Providers = new List<UserViewModel>();
                    }
                    return View(model);
                }

                // Validar TarifaBase
                var tarifaBase = model.CategoryData.TarifaBase;
                if (tarifaBase < 0.01m || tarifaBase > 1000000m)
                {
                    ModelState.AddModelError("CategoryData.TarifaBase", "La tarifa base debe estar entre 0.01 y 1,000,000.");
                    try
                    {
                        var allUsers = await _apiClient.GetAsync<List<UserViewModel>>("/api/admin/users") ?? new List<UserViewModel>();
                        ViewBag.Providers = allUsers.Where(u => u.Role == "Provider" || u.Role == "1").ToList();
                    }
                    catch
                    {
                        ViewBag.Providers = new List<UserViewModel>();
                    }
                    // Recargar fotos existentes
                    try
                    {
                        var machine = await _apiClient.GetMachineByIdAsync(id, token);
                        if (machine != null)
                        {
                            model.ExistingPhotos = machine.Photos ?? new List<string>();
                        }
                    }
                    catch { }
                    return View(model);
                }

                if (!ModelState.IsValid)
                {
                    try
                    {
                        var allUsers = await _apiClient.GetAsync<List<UserViewModel>>("/api/admin/users") ?? new List<UserViewModel>();
                        ViewBag.Providers = allUsers.Where(u => u.Role == "Provider" || u.Role == "1").ToList();
                    }
                    catch
                    {
                        ViewBag.Providers = new List<UserViewModel>();
                    }
                    // Recargar fotos existentes
                    try
                    {
                        var machine = await _apiClient.GetMachineByIdAsync(id, token);
                        if (machine != null)
                        {
                            model.ExistingPhotos = machine.Photos ?? new List<string>();
                        }
                    }
                    catch { }
                    return View(model);
                }

                // Convertir Category de string a enum numérico (int)
                int categoryNumber;
                if (int.TryParse(model.Category, out var categoryInt))
                {
                    categoryNumber = categoryInt;
                }
                else
                {
                    var categoryEnum = Enum.Parse<MachineCategory>(model.Category, ignoreCase: true);
                    categoryNumber = (int)categoryEnum;
                }

                // Obtener la máquina original para comparar cambios y guardar fotos
                var originalMachine = await _apiClient.GetMachineByIdAsync(id, token);
                if (originalMachine == null)
                {
                    TempData["Error"] = "No se pudo cargar la máquina original.";
                    try
                    {
                        var allUsers = await _apiClient.GetAsync<List<UserViewModel>>("/api/admin/users") ?? new List<UserViewModel>();
                        ViewBag.Providers = allUsers.Where(u => u.Role == "Provider" || u.Role == "1").ToList();
                    }
                    catch
                    {
                        ViewBag.Providers = new List<UserViewModel>();
                    }
                    return RedirectToAction("Index");
                }

                // Verificar si hay cambios (comparar con máquina original)
                bool hasChanges = 
                    title != originalMachine.Title ||
                    description != originalMachine.Description ||
                    categoryNumber.ToString() != originalMachine.Category ||
                    Math.Abs((double)(tarifaBase - originalMachine.CategoryData.TarifaBase)) > 0.01 ||
                    Math.Abs(model.Location.Latitude - originalMachine.Location.Latitude) > 0.0001 ||
                    Math.Abs(model.Location.Longitude - originalMachine.Location.Longitude) > 0.0001 ||
                    model.AvailableFrom.Date != originalMachine.AvailableFrom.Date ||
                    model.AvailableTo.Date != originalMachine.AvailableTo.Date ||
                    (model.NewPhotos != null && model.NewPhotos.Any()) ||
                    (!string.IsNullOrEmpty(PhotosToDelete) || (model.PhotosToDelete != null && model.PhotosToDelete.Any()));

                if (!hasChanges)
                {
                    TempData["Success"] = "No se detectaron cambios en la máquina.";
                    return RedirectToAction(nameof(Edit), new { id });
                }

                // Obtener providerId (del formulario o de la máquina original)
                var selectedProviderId = providerId ?? originalMachine.ProviderId;
                if (string.IsNullOrEmpty(selectedProviderId))
                {
                    TempData["Error"] = "No se pudo identificar al proveedor.";
                    model.ExistingPhotos = originalMachine.Photos ?? new List<string>();
                    try
                    {
                        var allUsers = await _apiClient.GetAsync<List<UserViewModel>>("/api/admin/users") ?? new List<UserViewModel>();
                        ViewBag.Providers = allUsers.Where(u => u.Role == "Provider" || u.Role == "1").ToList();
                    }
                    catch
                    {
                        ViewBag.Providers = new List<UserViewModel>();
                    }
                    return View(model);
                }

                // Guardar fotos existentes que NO se van a eliminar
                var photosToKeep = new List<string>();
                if (originalMachine.Photos != null && originalMachine.Photos.Any())
                {
                    // Obtener fotos a eliminar del formulario
                    var photosToDeleteJson = Request.Form["PhotosToDelete"].ToString();
                    var photosToDeleteList = new List<string>();
                    if (!string.IsNullOrEmpty(photosToDeleteJson))
                    {
                        try
                        {
                            photosToDeleteList = System.Text.Json.JsonSerializer.Deserialize<List<string>>(photosToDeleteJson) ?? new List<string>();
                        }
                        catch
                        {
                            photosToDeleteList = new List<string>();
                        }
                    }
                    if (!string.IsNullOrEmpty(PhotosToDelete))
                    {
                        photosToDeleteList.Add(PhotosToDelete);
                    }
                    if (model.PhotosToDelete != null && model.PhotosToDelete.Any())
                    {
                        photosToDeleteList.AddRange(model.PhotosToDelete);
                    }
                    
                    photosToKeep = originalMachine.Photos.Where(p => !photosToDeleteList.Contains(p)).ToList();
                }

                // Función para convertir decimales de formato español a inglés
                string FixDecimal(string value)
                {
                    return value?.Replace(",", ".") ?? "0";
                }

                // Usar ubicación original si el usuario NO la cambió
                double finalLatitude = model.LatitudeOriginal;
                double finalLongitude = model.LongitudeOriginal;
                
                // Si el usuario modificó la ubicación, usar la nueva
                if (model.UbicacionModificada)
                {
                    finalLatitude = model.Location.Latitude;
                    finalLongitude = model.Location.Longitude;
                }

                // Usar fechas del modelo (mantener las originales)
                var finalAvailableFrom = model.AvailableFrom;
                var finalAvailableTo = model.AvailableTo;

                // PASO 1: CREAR la nueva máquina PRIMERO (antes de eliminar la antigua)
                // Esto evita que se elimine la máquina si falla la creación
                var createDto = new
                {
                    Title = title,
                    Description = description,
                    Category = categoryNumber,
                    CategoryData = new
                    {
                        Hectareas = decimal.Parse(FixDecimal(model.CategoryData.Hectareas?.ToString() ?? "0"), System.Globalization.CultureInfo.InvariantCulture),
                        Toneladas = decimal.Parse(FixDecimal(model.CategoryData.Toneladas?.ToString() ?? "0"), System.Globalization.CultureInfo.InvariantCulture),
                        Kilometros = decimal.Parse(FixDecimal(model.CategoryData.Kilometros?.ToString() ?? "0"), System.Globalization.CultureInfo.InvariantCulture),
                        TarifaBase = decimal.Parse(FixDecimal(tarifaBase.ToString(System.Globalization.CultureInfo.InvariantCulture)), System.Globalization.CultureInfo.InvariantCulture),
                        TarifaOperador = decimal.Parse(FixDecimal(model.CategoryData.TarifaOperador?.ToString() ?? "0"), System.Globalization.CultureInfo.InvariantCulture),
                        WithOperator = model.CategoryData.WithOperator
                    },
                    Location = new
                    {
                        Latitude = finalLatitude,
                        Longitude = finalLongitude
                    },
                    AvailableFrom = finalAvailableFrom.ToUniversalTime(),
                    AvailableTo = finalAvailableTo.ToUniversalTime(),
                    ProviderId = selectedProviderId
                };

                Console.WriteLine($"[AdminMachinesController.Edit POST] Creating new machine with updated data");
                
                // Serializar con PascalCase (sin wrapper dto)
                var jsonOptions = new System.Text.Json.JsonSerializerOptions
                {
                    PropertyNamingPolicy = null, // Mantener PascalCase exacto
                    DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
                    WriteIndented = true
                };
                
                var json = System.Text.Json.JsonSerializer.Serialize(createDto, jsonOptions);
                var jsonContent = new System.Net.Http.StringContent(json, System.Text.Encoding.UTF8, "application/json");
                
                // Enviar POST directamente
                var configuration = HttpContext.RequestServices.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>();
                var baseAddress = configuration["ApiSettings:BaseUrl"];
                
                string newMachineId = null;
                using (var httpClient = new System.Net.Http.HttpClient())
                {
                    if (!string.IsNullOrEmpty(baseAddress))
                    {
                        httpClient.BaseAddress = new Uri(baseAddress);
                    }
                    
                    httpClient.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
                    
                    var response = await httpClient.PostAsync("/api/machines", jsonContent);
                    
                    if (!response.IsSuccessStatusCode)
                    {
                        var errorContent = await response.Content.ReadAsStringAsync();
                        Console.WriteLine($"[AdminMachinesController.Edit POST] Error creating machine: {errorContent}");
                        
                        // Intentar parsear el error de la API para mostrar mensaje detallado
                        string errorMessage = "Error al recrear la máquina.";
                        try
                        {
                            var errorObj = System.Text.Json.JsonSerializer.Deserialize<System.Text.Json.JsonElement>(errorContent);
                            if (errorObj.TryGetProperty("errors", out var errors))
                            {
                                var errorList = new System.Collections.Generic.List<string>();
                                foreach (var error in errors.EnumerateObject())
                                {
                                    foreach (var err in error.Value.EnumerateArray())
                                    {
                                        errorList.Add($"{error.Name}: {err.GetString()}");
                                    }
                                }
                                errorMessage = string.Join(" | ", errorList);
                            }
                            else if (errorObj.TryGetProperty("message", out var message))
                            {
                                errorMessage = message.GetString() ?? errorMessage;
                            }
                            else if (errorObj.TryGetProperty("title", out var titleProp))
                            {
                                errorMessage = titleProp.GetString() ?? errorMessage;
                            }
                        }
                        catch
                        {
                            // Si no se puede parsear, usar el contenido completo
                            if (!string.IsNullOrWhiteSpace(errorContent))
                            {
                                errorMessage = $"Error de la API: {errorContent}";
                            }
                        }
                        
                        ModelState.AddModelError("", errorMessage);
                        TempData["Error"] = errorMessage;
                        model.ExistingPhotos = originalMachine.Photos ?? new List<string>();
                        try
                        {
                            var allUsers = await _apiClient.GetAsync<List<UserViewModel>>("/api/admin/users") ?? new List<UserViewModel>();
                            ViewBag.Providers = allUsers.Where(u => u.Role == "Provider" || u.Role == "1").ToList();
                        }
                        catch
                        {
                            ViewBag.Providers = new List<UserViewModel>();
                        }
                        return View(model);
                    }
                    
                    // Intentar obtener el ID de la respuesta
                    var responseContent = await response.Content.ReadAsStringAsync();
                    Console.WriteLine($"[AdminMachinesController.Edit POST] Response content: {responseContent}");
                    try
                    {
                        var responseObj = System.Text.Json.JsonSerializer.Deserialize<System.Text.Json.JsonElement>(responseContent);
                        if (responseObj.TryGetProperty("id", out var idElement))
                        {
                            newMachineId = idElement.GetString();
                        }
                        else if (responseObj.TryGetProperty("Id", out var idElement2))
                        {
                            newMachineId = idElement2.GetString();
                        }
                        else if (responseObj.TryGetProperty("machineId", out var machineIdElement))
                        {
                            newMachineId = machineIdElement.GetString();
                        }
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"[AdminMachinesController.Edit POST] Error parsing response: {ex.Message}");
                        // Si no se puede obtener el ID de la respuesta, no continuar
                    }
                }
                
                if (string.IsNullOrEmpty(newMachineId))
                {
                    // IMPORTANTE: Si no se pudo obtener el ID, NO eliminar la máquina original
                    // La máquina original sigue existiendo, solo mostramos el error
                    Console.WriteLine($"[AdminMachinesController.Edit POST] Warning: Could not get new machine ID from response");
                    TempData["Error"] = "Error: No se pudo obtener el ID de la máquina recreada. La máquina original no fue modificada.";
                    model.ExistingPhotos = originalMachine.Photos ?? new List<string>();
                    try
                    {
                        var allUsers = await _apiClient.GetAsync<List<UserViewModel>>("/api/admin/users") ?? new List<UserViewModel>();
                        ViewBag.Providers = allUsers.Where(u => u.Role == "Provider" || u.Role == "1").ToList();
                    }
                    catch
                    {
                        ViewBag.Providers = new List<UserViewModel>();
                    }
                    return View(model);
                }

                Console.WriteLine($"[AdminMachinesController.Edit POST] New machine created successfully with ID: {newMachineId}");

                // PASO 2: Solo AHORA que la nueva máquina fue creada exitosamente, eliminar la antigua
                // Esto evita que se elimine la máquina si falla la creación
                Console.WriteLine($"[AdminMachinesController.Edit POST] Deleting old machine {id}");
                try
                {
                    await _apiClient.DeleteAsync($"/api/machines/{id}");
                    Console.WriteLine($"[AdminMachinesController.Edit POST] Old machine deleted successfully");
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[AdminMachinesController.Edit POST] Error deleting old machine: {ex.Message}");
                    // Intentar con endpoint alternativo
                    try
                    {
                        await _apiClient.DeleteAsync($"/api/provider/machines/{id}");
                        Console.WriteLine($"[AdminMachinesController.Edit POST] Old machine deleted via alternative endpoint");
                    }
                    catch (Exception ex2)
                    {
                        Console.WriteLine($"[AdminMachinesController.Edit POST] Error deleting old machine via alternative endpoint: {ex2.Message}");
                        // Avisar al usuario pero continuar (la nueva máquina ya fue creada)
                        TempData["Warning"] = "La máquina fue actualizada, pero no se pudo eliminar la versión anterior. Puede haber duplicados.";
                    }
                }

                // PASO 3: Subir fotos (existentes que se mantienen + nuevas)
                if (photosToKeep.Any() || (model.NewPhotos != null && model.NewPhotos.Any()))
                {
                    // Subir fotos existentes que se mantienen (descargar y re-subir)
                    foreach (var photoUrl in photosToKeep)
                    {
                        try
                        {
                            // Descargar la foto desde la URL
                            using var httpClient = new System.Net.Http.HttpClient();
                            var photoBytes = await httpClient.GetByteArrayAsync(photoUrl);
                            
                            // Crear un IFormFile temporal desde los bytes
                            var stream = new System.IO.MemoryStream(photoBytes);
                            var fileName = System.IO.Path.GetFileName(new Uri(photoUrl).LocalPath);
                            if (string.IsNullOrEmpty(fileName)) fileName = "photo.jpg";
                            var contentType = "image/jpeg";
                            if (photoUrl.ToLower().EndsWith(".png")) contentType = "image/png";
                            
                            var formFile = new Microsoft.AspNetCore.Http.FormFile(
                                stream, 0, photoBytes.Length, "file", fileName)
                            {
                                Headers = new Microsoft.AspNetCore.Http.HeaderDictionary(),
                                ContentType = contentType
                            };
                            
                            await _apiClient.UploadPhotoAsync(newMachineId, formFile, token);
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine($"[AdminMachinesController.Edit POST] Error re-uploading photo {photoUrl}: {ex.Message}");
                        }
                    }

                    // Subir fotos nuevas
                    if (model.NewPhotos != null && model.NewPhotos.Any())
                    {
                        foreach (var photo in model.NewPhotos)
                        {
                            try
                            {
                                await _apiClient.UploadPhotoAsync(newMachineId, photo, token);
                            }
                            catch (Exception ex)
                            {
                                Console.WriteLine($"[AdminMachinesController.Edit POST] Error uploading new photo: {ex.Message}");
                            }
                        }
                    }

                    // Establecer foto principal si se especificó
                    var mainPhotoUrl = MainPhotoUrl ?? model.MainPhotoUrl;
                    if (!string.IsNullOrEmpty(mainPhotoUrl))
                    {
                        try
                        {
                            await _apiClient.SetMainPhotoAsync(newMachineId, mainPhotoUrl, token);
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine($"[AdminMachinesController.Edit POST] Error setting main photo: {ex.Message}");
                        }
                    }
                }

                TempData["Success"] = "Máquina actualizada correctamente.";
                return RedirectToAction("Index", "AdminMachines");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[AdminMachinesController.Edit POST] Exception: {ex.Message}");
                Console.WriteLine($"[AdminMachinesController.Edit POST] StackTrace: {ex.StackTrace}");
                TempData["Error"] = "Error al actualizar la máquina.";
                try
                {
                    var allUsers = await _apiClient.GetAsync<List<UserViewModel>>("/api/admin/users") ?? new List<UserViewModel>();
                    ViewBag.Providers = allUsers.Where(u => u.Role == "Provider" || u.Role == "1").ToList();
                }
                catch
                {
                    ViewBag.Providers = new List<UserViewModel>();
                }
                // Recargar fotos existentes después de error
                try
                {
                    // Obtener el token nuevamente ya que no está disponible en el catch
                    var errorToken = HttpContext.Session.GetString("JWToken");
                    if (!string.IsNullOrEmpty(errorToken))
                    {
                        var machine = await _apiClient.GetMachineByIdAsync(id, errorToken);
                        if (machine != null)
                        {
                            model.ExistingPhotos = machine.Photos ?? new List<string>();
                            Console.WriteLine($"[AdminMachinesController.Edit POST] Reloaded photos after error: {model.ExistingPhotos?.Count ?? 0}");
                        }
                    }
                }
                catch (Exception reloadEx)
                {
                    Console.WriteLine($"[AdminMachinesController.Edit POST] Error reloading photos: {reloadEx.Message}");
                }
                return View(model);
            }
        }
    }
}

