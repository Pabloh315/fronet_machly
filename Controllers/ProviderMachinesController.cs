using Machly.Web.Services;
using Machly.Web.ViewModels;
using Microsoft.AspNetCore.Mvc;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Net.Http;
using System.Net.Http.Headers;

using Machly.Web.Enums;

namespace Machly.Web.Controllers
{
    public class ProviderMachinesController : Controller
    {
        private readonly IApiClient _apiClient;
        private readonly Machly.Web.Services.MachineCloneService _cloneService;

        public ProviderMachinesController(IApiClient apiClient, Machly.Web.Services.MachineCloneService cloneService)
        {
            _apiClient = apiClient;
            _cloneService = cloneService;
        }

        private IActionResult? ValidateProvider()
        {
            if (HttpContext.Session.GetString("JWToken") == null)
                return RedirectToAction("Login", "Account");
            
            // Allow both PROVIDER (1) and RENTER (2) to create machines
            // Like Facebook: users can be both buyers and sellers
            var role = HttpContext.Session.GetInt32("UserRole");
            if (role == null || (role != 1 && role != 2))
                 return RedirectToAction("AccessDenied", "Account");
            
            return null;
        }
        
        // Check if user has provider capabilities (has created at least one machine)
        private async Task<bool> UserHasProviderCapabilities()
        {
            try
            {
                var userId = HttpContext.Session.GetString("UserId");
                if (string.IsNullOrEmpty(userId)) return false;
                
                // Check if user has any machines (they become a provider when they create one)
                // Usar el endpoint correcto GET /api/machines/my
                var machines = await _apiClient.GetAsync<List<MachineViewModel>>("/api/machines/my");
                return machines != null && machines.Any();
            }
            catch
            {
                return false;
            }
        }

        public async Task<IActionResult> Index(double? lat, double? lng, double? radius, int? category)
        {
            var auth = ValidateProvider();
            if (auth != null) return auth;

            try
            {
                // Obtener el token de la sesión
                var token = HttpContext.Session.GetString("JWToken");
                if (string.IsNullOrEmpty(token))
                {
                    Console.WriteLine("[ProviderMachinesController.Index] No token found in session");
                    return RedirectToAction("Login", "Account");
                }

                Console.WriteLine($"[ProviderMachinesController.Index] Token found, length: {token.Length}");
                Console.WriteLine($"[ProviderMachinesController.Index] Calling GetMyMachinesAsync...");

                // Obtener las máquinas del proveedor
                var myMachines = await _apiClient.GetMyMachinesAsync(token);
                
                // Filtrar máquinas antiguas (que fueron reemplazadas por versiones nuevas)
                if (myMachines != null && myMachines.Any())
                {
                    // Obtener mapeo de máquinas antiguas a nuevas desde sesión
                    var oldToNewMapping = HttpContext.Session.GetString("MachineOldToNewMapping") ?? "{}";
                    var mappingDict = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(oldToNewMapping) ?? new Dictionary<string, string>();
                    var oldMachineIds = mappingDict.Keys.ToHashSet();
                    
                    // Filtrar máquinas que están en el mapeo (son antiguas y fueron reemplazadas)
                    myMachines = myMachines.Where(m => !oldMachineIds.Contains(m.Id)).ToList();
                    
                    // También identificar máquinas duplicadas (mismo título, mismo proveedor)
                    // y mantener solo la más reciente
                    var groupedByTitle = myMachines
                        .GroupBy(m => new { m.Title, m.ProviderId })
                        .Where(g => g.Count() > 1)
                        .ToList();
                    
                    foreach (var group in groupedByTitle)
                    {
                        // Ordenar por fecha de creación (más reciente primero)
                        var sorted = group.OrderByDescending(m => m.CreatedAt).ToList();
                        // Mantener solo la más reciente, las otras son antiguas
                        var toRemove = sorted.Skip(1).Select(m => m.Id).ToHashSet();
                        myMachines = myMachines.Where(m => !toRemove.Contains(m.Id)).ToList();
                    }
                    
                    // También filtrar máquinas con "OLD_" en el título por si acaso
                    myMachines = myMachines.Where(m => !m.Title.StartsWith("OLD_", StringComparison.OrdinalIgnoreCase)).ToList();
                }
                
                Console.WriteLine($"[ProviderMachinesController.Index] My machines received: {myMachines?.Count ?? 0}");
                
                // Enrich with provider name if empty
                if (myMachines != null && myMachines.Any())
                {
                    var userId = HttpContext.Session.GetString("UserId");
                    if (!string.IsNullOrEmpty(userId))
                    {
                        try
                        {
                            var user = await _apiClient.GetAsync<UserViewModel>($"/api/users/{userId}");
                            if (user != null)
                            {
                                var providerName = $"{user.Name} {user.Lastname}".Trim();
                                foreach (var machine in myMachines)
                                {
                                    if (string.IsNullOrEmpty(machine.ProviderName))
                                    {
                                        machine.ProviderName = providerName;
                                    }
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine($"[ProviderMachinesController.Index] Error enriching provider names: {ex.Message}");
                        }
                    }
                }

                // Solo retornar las máquinas del proveedor
                ViewBag.MyMachines = myMachines ?? new List<MachineViewModel>();
                
                return View(myMachines ?? new List<MachineViewModel>());
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[ProviderMachinesController.Index] Exception: {ex.Message}");
                Console.WriteLine($"[ProviderMachinesController.Index] StackTrace: {ex.StackTrace}");
                return View(new List<MachineViewModel>());
            }
        }

        public async Task<IActionResult> Explore(double? lat, double? lng, double? radius, int? category)
        {
            var auth = ValidateProvider();
            if (auth != null) return auth;

            try
            {
                // Obtener todas las máquinas públicas para explorar
                var allMachines = new List<MachineViewModel>();
                try
                {
                    // Construir query string para filtros
                    var queryParams = new List<string>();
                    if (lat.HasValue) queryParams.Add($"lat={lat.Value}");
                    if (lng.HasValue) queryParams.Add($"lng={lng.Value}");
                    if (radius.HasValue) queryParams.Add($"radius={radius.Value}");
                    if (category.HasValue) queryParams.Add($"category={category.Value}");
                    
                    var queryString = queryParams.Any() ? "?" + string.Join("&", queryParams) : "";
                    allMachines = await _apiClient.GetAsync<List<MachineViewModel>>($"/api/machines{queryString}") ?? new List<MachineViewModel>();
                    
                    // Filtrar máquinas antiguas (que fueron reemplazadas por versiones nuevas)
                    if (allMachines != null && allMachines.Any())
                    {
                        // Obtener mapeo de máquinas antiguas a nuevas
                        var oldToNewMapping = HttpContext.Session.GetString("MachineOldToNewMapping") ?? "{}";
                        var mappingDict = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(oldToNewMapping) ?? new Dictionary<string, string>();
                        var oldMachineIds = mappingDict.Keys.ToHashSet();
                        
                        // Filtrar máquinas que están en el mapeo (son antiguas y fueron reemplazadas)
                        allMachines = allMachines.Where(m => !oldMachineIds.Contains(m.Id)).ToList();
                        
                        // También filtrar máquinas con "OLD_" en el título por si acaso
                        allMachines = allMachines.Where(m => !m.Title.StartsWith("OLD_", StringComparison.OrdinalIgnoreCase)).ToList();
                    }
                    
                    // Enriquecer con nombres de proveedores
                    await EnrichMachinesWithProviderNames(allMachines);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[ProviderMachinesController.Explore] Error loading all machines: {ex.Message}");
                    allMachines = new List<MachineViewModel>();
                }

                // Obtener categorías para el filtro
                var categories = new List<string> { "Servicios", "Semillas", "Caña" };
                ViewBag.Categories = categories;
                ViewBag.AllMachines = allMachines;
                
                return View(allMachines ?? new List<MachineViewModel>());
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[ProviderMachinesController.Explore] Exception: {ex.Message}");
                Console.WriteLine($"[ProviderMachinesController.Explore] StackTrace: {ex.StackTrace}");
                return View(new List<MachineViewModel>());
            }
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

        public IActionResult Create()
        {
            var auth = ValidateProvider();
            if (auth != null) return auth;

            return View(new CreateMachineViewModel 
            { 
                Title = string.Empty, 
                Description = string.Empty, 
                CategoryData = new CategoryDataViewModel(), 
                Location = new LocationViewModel() 
            });
        }

        [HttpPost]
        public async Task<IActionResult> Create(CreateMachineViewModel model)
        {
            var auth = ValidateProvider();
            if (auth != null) return auth;

            // Validar que el modelo no sea null
            if (model == null)
            {
                ModelState.AddModelError("", "Los datos del formulario no son válidos.");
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

            // Validar que la ubicación esté seleccionada (después de asegurar que Location no es null)
            if (model.Location.Latitude == 0 && model.Location.Longitude == 0)
            {
                ModelState.AddModelError("Location.Latitude", "Debe seleccionar una ubicación en el mapa.");
                return View(model);
            }

            if (!ModelState.IsValid) return View(model);

            // Validaciones adicionales según la API
            if (string.IsNullOrWhiteSpace(model.Title) || model.Title.Trim().Length < 5)
            {
                ModelState.AddModelError("Title", "El título debe tener al menos 5 caracteres (requisito de la API).");
                return View(model);
            }

            if (string.IsNullOrWhiteSpace(model.Description) || model.Description.Trim().Length < 10)
            {
                ModelState.AddModelError("Description", "La descripción es obligatoria y debe tener al menos 10 caracteres (requisito de la API).");
                return View(model);
            }

            if (model.CategoryData.TarifaBase < 0.01m || model.CategoryData.TarifaBase > 1000000m)
            {
                ModelState.AddModelError("CategoryData.TarifaBase", "La tarifa base debe estar entre 0.01 y 1,000,000.");
                return View(model);
            }

            try
            {
                var userId = HttpContext.Session.GetString("UserId");
                var userRole = HttpContext.Session.GetInt32("UserRole");
                var token = HttpContext.Session.GetString("JWToken");
                
                // Verificar que el usuario esté autenticado
                if (string.IsNullOrEmpty(token))
                {
                    ModelState.AddModelError("", "Tu sesión ha expirado. Por favor, inicia sesión nuevamente.");
                    return RedirectToAction("Login", "Account");
                }
                
                // Si el usuario es RENTER (2), actualizar su rol a PROVIDER (1) antes de crear la máquina
                // Esto permite que los rentadores se conviertan en proveedores al publicar su primera máquina
                bool wasRenter = userRole == 2;
                if (wasRenter && !string.IsNullOrEmpty(userId))
                {
                    try
                    {
                        Console.WriteLine($"[ProviderMachinesController.Create] User {userId} is RENTER, updating to PROVIDER");
                        
                        // Usar el endpoint /api/users/{userId}/role para actualizar el rol de RENTER a PROVIDER
                        // Este endpoint devuelve un nuevo token JWT con el rol actualizado
                        var newToken = await _apiClient.UpdateUserRoleAsync(userId, 1); // Provider = 1
                        
                        if (newToken != null)
                        {
                            // Actualizar el token en la sesión con el nuevo token que incluye el rol actualizado
                            HttpContext.Session.SetString("JWToken", newToken);
                            Console.WriteLine($"[ProviderMachinesController.Create] Token updated in session");
                        }
                        else
                        {
                            // Si no se devuelve un nuevo token, el token actual debería seguir funcionando
                            // pero con el rol actualizado en el backend
                            Console.WriteLine($"[ProviderMachinesController.Create] No new token returned, but role should be updated");
                        }
                        
                        // Actualizar la sesión con el nuevo rol
                        HttpContext.Session.SetInt32("UserRole", 1);
                        Console.WriteLine($"[ProviderMachinesController.Create] Role updated to PROVIDER in session");
                        
                        // Actualizar el token para usarlo en las siguientes llamadas
                        token = HttpContext.Session.GetString("JWToken");
                    }
                    catch (Exception ex)
                    {
                        // Si falla la actualización del rol, mostrar error y no continuar
                        Console.WriteLine($"[ProviderMachinesController.Create] Error updating role: {ex.Message}");
                        ModelState.AddModelError("", "No se pudo actualizar tu rol a proveedor. Intenta nuevamente.");
                        return View(model);
                    }
                }
                
                // Validar y ajustar valores antes de enviar
                var title = model.Title?.Trim() ?? string.Empty;
                var description = model.Description?.Trim() ?? string.Empty;
                
                // Asegurar que Title tenga al menos 5 caracteres
                if (string.IsNullOrWhiteSpace(title) || title.Length < 5)
                {
                    ModelState.AddModelError("Title", "El título debe tener al menos 5 caracteres.");
                    return View(model);
                }
                
                // Asegurar que Description tenga al menos 10 caracteres
                if (string.IsNullOrWhiteSpace(description) || description.Length < 10)
                {
                    ModelState.AddModelError("Description", "La descripción debe tener al menos 10 caracteres.");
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
                    return View(model);
                }
                
                // Validar que Category sea un string válido
                if (string.IsNullOrWhiteSpace(model.Category))
                {
                    ModelState.AddModelError("Category", "Debe seleccionar una categoría.");
                    return View(model);
                }
                
                // Asegurar que Category sea uno de los valores válidos (números o strings)
                var validCategories = new[] { "0", "1", "2", "Servicios", "Semillas", "Caña" };
                if (!validCategories.Contains(model.Category))
                {
                    ModelState.AddModelError("Category", "La categoría seleccionada no es válida.");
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
                // NO incluir availableFrom y availableTo porque la API NO los acepta
                // La disponibilidad se registra mediante POST /api/provider/machines/{id}/calendar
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
                    }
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
                
                // Enviar directamente con HttpClient
                // Obtener el token actualizado (puede haber cambiado si se actualizó el rol)
                var sessionToken = HttpContext.Session.GetString("JWToken");
                if (string.IsNullOrEmpty(sessionToken))
                {
                    ModelState.AddModelError("", "Tu sesión ha expirado. Por favor, inicia sesión nuevamente.");
                    return RedirectToAction("Login", "Account");
                }
                using (var httpClient = new System.Net.Http.HttpClient())
                {
                    var baseAddress = HttpContext.RequestServices.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>()["ApiSettings:BaseUrl"];
                    if (!string.IsNullOrEmpty(baseAddress))
                    {
                        httpClient.BaseAddress = new Uri(baseAddress);
                    }
                    
                    if (!string.IsNullOrEmpty(sessionToken))
                    {
                        httpClient.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", sessionToken);
                    }
                    
                    var response = await httpClient.PostAsync("/api/provider/machines", jsonContent);
                    
                    string newMachineId = null;
                    
                    // Manejo seguro de la respuesta
                    if (response.IsSuccessStatusCode)
                    {
                        // Intentar obtener el ID de la máquina creada
                        var responseContent = await response.Content.ReadAsStringAsync();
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
                            Console.WriteLine($"[ProviderMachinesController.Create] Error parsing response: {ex.Message}");
                        }
                    }
                    else
                    {
                        // Error real de la API
                        var errorContent = await response.Content.ReadAsStringAsync();
                        throw new System.Net.Http.HttpRequestException($"API Error ({response.StatusCode}): {errorContent}");
                    }
                    
                    // PASO 2: Crear el bloque de calendario con las fechas del formulario
                    if (!string.IsNullOrEmpty(newMachineId))
                    {
                        try
                        {
                            // Convertir fechas a formato ISO (yyyy-MM-ddTHH:mm:ssZ)
                            var startDate = model.AvailableFrom.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ");
                            var endDate = model.AvailableTo.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ");
                            
                            // Crear bloque de calendario con el rango de disponibilidad
                            // El DTO debe tener "start" y "end" en minúsculas según BlockDatesDto
                            var calendarDto = new
                            {
                                start = startDate,
                                end = endDate
                            };
                            
                            // Serializar con camelCase para que "start" y "end" queden en minúsculas
                            var calendarJsonOptions = new System.Text.Json.JsonSerializerOptions
                            {
                                PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase,
                                DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
                            };
                            var calendarJson = System.Text.Json.JsonSerializer.Serialize(calendarDto, calendarJsonOptions);
                            var calendarContent = new System.Net.Http.StringContent(calendarJson, System.Text.Encoding.UTF8, "application/json");
                            
                            Console.WriteLine($"[ProviderMachinesController.Create] Creating calendar for machine {newMachineId} with dates: {startDate} - {endDate}");
                            
                            var calendarResponse = await httpClient.PostAsync($"/api/provider/machines/{newMachineId}/calendar", calendarContent);
                            if (!calendarResponse.IsSuccessStatusCode)
                            {
                                var errorContent = await calendarResponse.Content.ReadAsStringAsync();
                                Console.WriteLine($"[ProviderMachinesController.Create] Error creating calendar: {errorContent}");
                                ModelState.AddModelError("", $"La máquina se creó pero no se pudo registrar la disponibilidad. Error: {errorContent}");
                            }
                            else
                            {
                                Console.WriteLine($"[ProviderMachinesController.Create] Calendar created successfully for machine {newMachineId}");
                            }
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine($"[ProviderMachinesController.Create] Error creating calendar: {ex.Message}");
                            ModelState.AddModelError("", $"La máquina se creó pero no se pudo registrar la disponibilidad. Error: {ex.Message}");
                        }
                    }
                } // Cerrar bloque using del HttpClient

                // Si el usuario era RENTER y ahora es PROVIDER, mostrar mensaje especial
                if (wasRenter)
                {
                    TempData["SuccessMessage"] = "¡Felicidades! Has creado tu primera máquina y ahora eres un Proveedor. Puedes gestionar tus máquinas desde el panel de Proveedor.";
                }
                else
                {
                    TempData["SuccessMessage"] = "Máquina creada exitosamente.";
                }
                
                return RedirectToAction(nameof(Index));
            }
            catch (UnauthorizedAccessException ex)
            {
                ModelState.AddModelError("", ex.Message);
                return RedirectToAction("Login", "Account");
            }
            catch (HttpRequestException ex)
            {
                var errorMessage = "Error al crear la máquina.";
                
                // Si es un error 403 (Forbidden), puede ser un problema de permisos o token
                if (ex.Message.Contains("Forbidden") || ex.Message.Contains("403"))
                {
                    errorMessage = "No tienes permisos para realizar esta acción. Verifica que tu sesión sea válida y que tengas los permisos necesarios.";
                    
                    // Verificar si el token existe
                    var token = HttpContext.Session.GetString("JWToken");
                    if (string.IsNullOrEmpty(token))
                    {
                        return RedirectToAction("Login", "Account");
                    }
                }
                
                ModelState.AddModelError("", $"{errorMessage} Detalles: {ex.Message}");
                return View(model);
            }
            catch (Exception ex)
            {
                ModelState.AddModelError("", $"Error al crear la máquina: {ex.Message}");
                return View(model);
            }
        }

        public async Task<IActionResult> Edit(string id)
        {
            var auth = ValidateProvider();
            if (auth != null) return auth;

            try
            {
                var token = HttpContext.Session.GetString("JWToken");
                if (string.IsNullOrEmpty(token))
                {
                    return RedirectToAction("Login", "Account");
                }
                
                var machine = await _apiClient.GetAsync<MachineViewModel>($"/api/machines/{id}");
                
                // Enrich with provider name if empty
                if (string.IsNullOrEmpty(machine.ProviderName) && !string.IsNullOrEmpty(machine.ProviderId))
                {
                    try
                    {
                        var user = await _apiClient.GetAsync<UserViewModel>($"/api/users/{machine.ProviderId}");
                        if (user != null)
                        {
                            machine.ProviderName = $"{user.Name} {user.Lastname}".Trim();
                        }
                    }
                    catch { }
                }
                
                // Convertir Category de string a número para el select
                // La API puede devolver "Servicios", "Semillas", "Caña" o "0", "1", "2"
                string categoryValue = machine.Category;
                if (!string.IsNullOrEmpty(categoryValue) && !int.TryParse(categoryValue, out _))
                {
                    // Si es string, convertirlo a número
                    var categoryEnum = Enum.Parse<Machly.Web.Enums.MachineCategory>(categoryValue, ignoreCase: true);
                    categoryValue = ((int)categoryEnum).ToString();
                }
                
                // Cargar fechas reales desde el calendario si existe
                DateTime availableFrom = default(DateTime);
                DateTime availableTo = default(DateTime);
                
                try
                {
                    var calendarEntries = await _apiClient.GetMachineCalendarAsync(id, token);
                    if (calendarEntries != null && calendarEntries.Any())
                    {
                        // Obtener el rango del primer bloque (asumiendo que hay un solo bloque de disponibilidad)
                        var firstEntry = calendarEntries.First();
                        availableFrom = firstEntry.Start;
                        availableTo = firstEntry.End;
                        Console.WriteLine($"[ProviderMachinesController.Edit] Loaded dates from calendar: {availableFrom} - {availableTo}");
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[ProviderMachinesController.Edit] Error getting calendar: {ex.Message}");
                }
                
                // Si no se obtuvo del calendario, usar AvailableFrom/AvailableTo de la máquina
                if (availableFrom == default(DateTime) || availableFrom.Year < 2000)
                {
                    availableFrom = machine.AvailableFrom;
                    if (availableFrom == default(DateTime) || availableFrom.Year < 2000)
                    {
                        var currentYear = DateTime.UtcNow.Year;
                        availableFrom = new DateTime(currentYear, 1, 1);
                    }
                }
                
                if (availableTo == default(DateTime) || availableTo.Year < 2000)
                {
                    availableTo = machine.AvailableTo;
                    if (availableTo == default(DateTime) || availableTo.Year < 2000)
                    {
                        availableTo = new DateTime(2030, 12, 31);
                    }
                }
                
                var model = new CreateMachineViewModel
                {
                    Id = machine.Id,
                    Title = machine.Title,
                    Description = machine.Description,
                    Category = categoryValue, // Ahora es "0", "1", o "2" para el select
                    CategoryData = machine.CategoryData ?? new CategoryDataViewModel(),
                    Location = machine.Location ?? new LocationViewModel(),
                    ExistingPhotos = machine.Photos ?? new List<string>(),
                    AvailableFrom = availableFrom,
                    AvailableTo = availableTo,
                    // Mantener ubicación original
                    LatitudeOriginal = machine.Location?.Latitude ?? 0,
                    LongitudeOriginal = machine.Location?.Longitude ?? 0,
                    UbicacionModificada = false
                };
                return View(model);
            }
            catch
            {
                return RedirectToAction(nameof(Index));
            }
        }

        [HttpPost]
        public async Task<IActionResult> Edit(CreateMachineViewModel model)
        {
            var auth = ValidateProvider();
            if (auth != null) return auth;

            try
            {
                var token = HttpContext.Session.GetString("JWToken");
                if (string.IsNullOrEmpty(token))
                {
                    return RedirectToAction("Login", "Account");
                }

                // Obtener la máquina original para comparar cambios
                var originalMachine = await _apiClient.GetMachineByIdAsync(model.Id, token);
                if (originalMachine == null)
                {
                    TempData["Error"] = "No se pudo cargar la máquina original.";
                    return RedirectToAction(nameof(Index));
                }

                // Validar que el modelo no sea null
                if (model == null)
                {
                    ModelState.AddModelError("", "Los datos del formulario no son válidos.");
                    return View(model);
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
                    model.ExistingPhotos = originalMachine.Photos ?? new List<string>();
                    return View(model);
                }
                
                // Asegurar que Description tenga al menos 10 caracteres
                if (string.IsNullOrWhiteSpace(description) || description.Length < 10)
                {
                    ModelState.AddModelError("Description", "La descripción debe tener al menos 10 caracteres.");
                    model.ExistingPhotos = originalMachine.Photos ?? new List<string>();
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
                    model.ExistingPhotos = originalMachine.Photos ?? new List<string>();
                    return View(model);
                }

                // Validar que Category sea un string válido
                if (string.IsNullOrWhiteSpace(model.Category))
                {
                    ModelState.AddModelError("Category", "Debe seleccionar una categoría.");
                    model.ExistingPhotos = originalMachine.Photos ?? new List<string>();
                    return View(model);
                }

                // Asegurar que Category sea uno de los valores válidos (números o strings)
                var validCategories = new[] { "0", "1", "2", "Servicios", "Semillas", "Caña" };
                if (!validCategories.Contains(model.Category))
                {
                    ModelState.AddModelError("Category", "La categoría seleccionada no es válida.");
                    model.ExistingPhotos = originalMachine.Photos ?? new List<string>();
                    return View(model);
                }

                // Convertir Category a enum numérico (int)
                int categoryNumber;
                if (int.TryParse(model.Category, out var categoryInt))
                {
                    categoryNumber = categoryInt;
                }
                else
                {
                    var categoryEnum = Enum.Parse<Machly.Web.Enums.MachineCategory>(model.Category, ignoreCase: true);
                    categoryNumber = (int)categoryEnum;
                }

                // Verificar si hay cambios (comparar con máquina original)
                // NO comparar AvailableFrom/AvailableTo porque ahora se manejan en el calendario
                bool hasChanges = 
                    title != originalMachine.Title ||
                    description != originalMachine.Description ||
                    categoryNumber.ToString() != originalMachine.Category ||
                    Math.Abs((double)(tarifaBase - originalMachine.CategoryData.TarifaBase)) > 0.01 ||
                    Math.Abs(model.Location.Latitude - originalMachine.Location.Latitude) > 0.0001 ||
                    Math.Abs(model.Location.Longitude - originalMachine.Location.Longitude) > 0.0001 ||
                    (model.NewPhotos != null && model.NewPhotos.Any()) ||
                    (model.PhotosToDelete != null && model.PhotosToDelete.Any());
                
                // Verificar si hay cambios en el calendario (disponibilidad)
                bool calendarChanged = false;
                try
                {
                    var existingCalendar = await _apiClient.GetMachineCalendarAsync(model.Id, token);
                    if (existingCalendar != null && existingCalendar.Any())
                    {
                        // Si hay un bloque existente, verificar si cambió
                        var firstEntry = existingCalendar.First();
                        if (firstEntry.Start.Date != model.AvailableFrom.Date || 
                            firstEntry.End.Date != model.AvailableTo.Date)
                        {
                            calendarChanged = true;
                        }
                    }
                    else
                    {
                        // Si no hay bloques pero se definieron fechas, hay cambio
                        if (model.AvailableFrom.Year >= 2000 && model.AvailableTo.Year >= 2000)
                        {
                            calendarChanged = true;
                        }
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[ProviderMachinesController.Edit] Error checking calendar: {ex.Message}");
                    // Si hay fechas definidas, asumir que hay cambio
                    if (model.AvailableFrom.Year >= 2000 && model.AvailableTo.Year >= 2000)
                    {
                        calendarChanged = true;
                    }
                }
                
                hasChanges = hasChanges || calendarChanged;

                if (!hasChanges)
                {
                    TempData["Success"] = "No se detectaron cambios en la máquina.";
                    return RedirectToAction(nameof(Index));
                }

                // Obtener userId del proveedor actual
                var userId = HttpContext.Session.GetString("UserId");
                if (string.IsNullOrEmpty(userId))
                {
                    TempData["Error"] = "No se pudo identificar al usuario.";
                    model.ExistingPhotos = originalMachine.Photos ?? new List<string>();
                    return View(model);
                }

                // Guardar fotos existentes que NO se van a eliminar
                var photosToKeep = new List<string>();
                if (originalMachine.Photos != null && originalMachine.Photos.Any())
                {
                    // Obtener fotos a eliminar del formulario
                    var photosToDeleteJson = Request.Form["PhotosToDelete"].ToString();
                    var photosToDelete = new List<string>();
                    if (!string.IsNullOrEmpty(photosToDeleteJson))
                    {
                        try
                        {
                            photosToDelete = System.Text.Json.JsonSerializer.Deserialize<List<string>>(photosToDeleteJson) ?? new List<string>();
                        }
                        catch
                        {
                            photosToDelete = new List<string>();
                        }
                    }
                    if (model.PhotosToDelete != null && model.PhotosToDelete.Any())
                    {
                        photosToDelete.AddRange(model.PhotosToDelete);
                    }
                    
                    photosToKeep = originalMachine.Photos.Where(p => !photosToDelete.Contains(p)).ToList();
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

                // Actualizar Location en el modelo para que el servicio use la ubicación correcta
                model.Location.Latitude = finalLatitude;
                model.Location.Longitude = finalLongitude;

                // Actualizar TarifaBase en el modelo
                model.CategoryData.TarifaBase = tarifaBase;

                // PASO 1: Intentar PUT primero
                Console.WriteLine($"[ProviderMachinesController.Edit POST] Attempting PUT for machine {model.Id}");
                bool putSucceeded = false;
                string newMachineId = model.Id; // Por defecto, mantener el mismo ID
                
                // NO incluir availableFrom y availableTo porque la API NO los acepta
                // La disponibilidad se actualiza mediante el calendario
                var updateDto = new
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
                    }
                };
                
                try
                {
                    var configuration = HttpContext.RequestServices.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>();
                    var baseAddress = configuration["ApiSettings:BaseUrl"];
                    
                    using (var httpClient = new System.Net.Http.HttpClient())
                    {
                        if (!string.IsNullOrEmpty(baseAddress))
                        {
                            httpClient.BaseAddress = new Uri(baseAddress);
                        }
                        
                        httpClient.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
                        
                        var jsonOptions = new System.Text.Json.JsonSerializerOptions
                        {
                            PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase,
                            DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
                        };
                        var json = System.Text.Json.JsonSerializer.Serialize(updateDto, jsonOptions);
                        var jsonContent = new System.Net.Http.StringContent(json, System.Text.Encoding.UTF8, "application/json");
                        
                        var putResponse = await httpClient.PutAsync($"/api/provider/machines/{model.Id}", jsonContent);
                        
                        if (putResponse.IsSuccessStatusCode)
                        {
                            putSucceeded = true;
                            Console.WriteLine($"[ProviderMachinesController.Edit POST] PUT succeeded");
                            
                            // Actualizar el calendario: eliminar entradas antiguas y crear nueva
                            try
                            {
                                // Obtener entradas actuales del calendario
                                var currentCalendar = await _apiClient.GetMachineCalendarAsync(model.Id, token);
                                
                                // Eliminar todas las entradas existentes (excepto reservas)
                                // Nota: Asumimos que las reservas tienen un ID diferente o se identifican de otra manera
                                // Por ahora, eliminamos todas y luego recreamos solo la disponibilidad
                                if (currentCalendar != null && currentCalendar.Any())
                                {
                                    foreach (var entry in currentCalendar)
                                    {
                                        if (!string.IsNullOrEmpty(entry.Id))
                                        {
                                            try
                                            {
                                                await _apiClient.DeleteAsync($"/api/provider/machines/{model.Id}/calendar/{entry.Id}");
                                                Console.WriteLine($"[ProviderMachinesController.Edit POST] Deleted calendar entry {entry.Id}");
                                            }
                                            catch (Exception ex)
                                            {
                                                Console.WriteLine($"[ProviderMachinesController.Edit POST] Error deleting calendar entry {entry.Id}: {ex.Message}");
                                            }
                                        }
                                    }
                                }
                                
                                // Crear nueva entrada con las fechas actualizadas
                                if (model.AvailableFrom.Year >= 2000 && model.AvailableTo.Year >= 2000)
                                {
                                    var startDate = model.AvailableFrom.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ");
                                    var endDate = model.AvailableTo.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ");
                                    
                                    var calendarDto = new
                                    {
                                        start = startDate,
                                        end = endDate
                                    };
                                    await _apiClient.PostAsync($"/api/provider/machines/{model.Id}/calendar", calendarDto);
                                    Console.WriteLine($"[ProviderMachinesController.Edit POST] Updated calendar entry for machine {model.Id}");
                                }
                            }
                            catch (Exception ex)
                            {
                                Console.WriteLine($"[ProviderMachinesController.Edit POST] Error updating calendar after PUT: {ex.Message}");
                            }
                        }
                        else if (putResponse.StatusCode == System.Net.HttpStatusCode.MethodNotAllowed) // 405
                        {
                            Console.WriteLine($"[ProviderMachinesController.Edit POST] PUT returned 405, falling back to DELETE+POST");
                            putSucceeded = false;
                        }
                        else
                        {
                            var errorContent = await putResponse.Content.ReadAsStringAsync();
                            throw new System.Net.Http.HttpRequestException($"PUT failed ({putResponse.StatusCode}): {errorContent}");
                        }
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[ProviderMachinesController.Edit POST] PUT failed: {ex.Message}");
                    putSucceeded = false;
                }

                // PASO 2: Si PUT falló con 405, hacer DELETE+POST preservando reservas
                if (!putSucceeded)
                {
                    Console.WriteLine($"[ProviderMachinesController.Edit POST] Using DELETE+POST fallback");
                    
                    // Obtener todas las reservas vigentes ANTES del DELETE
                    List<ViewModels.CalendarEntryViewModel> existingCalendarEntries = new List<ViewModels.CalendarEntryViewModel>();
                    try
                    {
                        existingCalendarEntries = await _apiClient.GetMachineCalendarAsync(model.Id, token);
                        Console.WriteLine($"[ProviderMachinesController.Edit POST] Preserving {existingCalendarEntries.Count} calendar entries");
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"[ProviderMachinesController.Edit POST] Error getting calendar entries: {ex.Message}");
                    }

                    // DELETE la máquina antigua
                    Console.WriteLine($"[ProviderMachinesController.Edit POST] Deleting old machine {model.Id}");
                    try
                    {
                        await _apiClient.DeleteAsync($"/api/provider/machines/{model.Id}");
                        Console.WriteLine($"[ProviderMachinesController.Edit POST] Old machine deleted successfully");
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"[ProviderMachinesController.Edit POST] Error deleting old machine (ignored): {ex.Message}");
                    }

                    // POST crear nueva máquina con datos editados
                    Console.WriteLine($"[ProviderMachinesController.Edit POST] Creating new machine with updated data");
                    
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
                        availableFrom = model.AvailableFrom.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ"),
                        availableTo = model.AvailableTo.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ"),
                        ProviderId = userId
                    };

                    // Serializar con PascalCase para la mayoría, pero camelCase para availableFrom/availableTo
                    var jsonOptions = new System.Text.Json.JsonSerializerOptions
                    {
                        PropertyNamingPolicy = null, // Mantener PascalCase
                        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
                        WriteIndented = true
                    };

                    var json = System.Text.Json.JsonSerializer.Serialize(createDto, jsonOptions);
                    var jsonContent = new System.Net.Http.StringContent(json, System.Text.Encoding.UTF8, "application/json");

                    // Enviar POST a /api/provider/machines
                    var configuration2 = HttpContext.RequestServices.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>();
                    var baseAddress2 = configuration2["ApiSettings:BaseUrl"];
                    
                    using (var httpClient2 = new System.Net.Http.HttpClient())
                    {
                        if (!string.IsNullOrEmpty(baseAddress2))
                        {
                            httpClient2.BaseAddress = new Uri(baseAddress2);
                        }
                        
                        httpClient2.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
                        
                        var response = await httpClient2.PostAsync("/api/provider/machines", jsonContent);
                        
                        if (!response.IsSuccessStatusCode)
                        {
                            var errorContent = await response.Content.ReadAsStringAsync();
                            Console.WriteLine($"[ProviderMachinesController.Edit POST] Error creating machine: {errorContent}");
                            
                            string errorMessage = "Error actualizando la máquina. Intenta nuevamente.";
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
                            }
                            catch { }
                            
                            ModelState.AddModelError("", errorMessage);
                            TempData["Error"] = errorMessage;
                            model.ExistingPhotos = originalMachine.Photos ?? new List<string>();
                            return View(model);
                        }
                        
                        // Obtener el ID de la nueva máquina
                        var responseContent = await response.Content.ReadAsStringAsync();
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
                            Console.WriteLine($"[ProviderMachinesController.Edit POST] Error parsing response: {ex.Message}");
                        }
                    }

                    if (string.IsNullOrEmpty(newMachineId))
                    {
                        TempData["Error"] = "Error actualizando la máquina. Intenta nuevamente.";
                        model.ExistingPhotos = originalMachine.Photos ?? new List<string>();
                        return View(model);
                    }

                    Console.WriteLine($"[ProviderMachinesController.Edit POST] New machine created successfully with ID: {newMachineId}");

                    // Restaurar las reservas preservadas (solo las que son reservas, no la disponibilidad)
                    // Nota: Asumimos que las reservas se identifican de alguna manera diferente
                    // Por ahora, restauramos todas las entradas excepto la de disponibilidad principal
                    if (existingCalendarEntries != null && existingCalendarEntries.Any())
                    {
                        Console.WriteLine($"[ProviderMachinesController.Edit POST] Restoring {existingCalendarEntries.Count} calendar entries");
                        foreach (var entry in existingCalendarEntries)
                        {
                            try
                            {
                                // Convertir a formato ISO string
                                var startDate = entry.Start.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ");
                                var endDate = entry.End.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ");
                                
                                var calendarDto = new
                                {
                                    start = startDate,
                                    end = endDate
                                };
                                await _apiClient.PostAsync($"/api/provider/machines/{newMachineId}/calendar", calendarDto);
                                Console.WriteLine($"[ProviderMachinesController.Edit POST] Restored calendar entry: {startDate} - {endDate}");
                            }
                            catch (Exception ex)
                            {
                                Console.WriteLine($"[ProviderMachinesController.Edit POST] Error restoring calendar entry: {ex.Message}");
                            }
                        }
                    }
                    
                    // Crear el nuevo bloque de disponibilidad con el rango actualizado
                    if (model.AvailableFrom.Year >= 2000 && model.AvailableTo.Year >= 2000)
                    {
                        try
                        {
                            // Convertir a formato ISO string
                            var startDate = model.AvailableFrom.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ");
                            var endDate = model.AvailableTo.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ");
                            
                            var calendarDto = new
                            {
                                start = startDate,
                                end = endDate
                            };
                            await _apiClient.PostAsync($"/api/provider/machines/{newMachineId}/calendar", calendarDto);
                            Console.WriteLine($"[ProviderMachinesController.Edit POST] Created new availability calendar entry for machine {newMachineId}: {startDate} - {endDate}");
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine($"[ProviderMachinesController.Edit POST] Error creating calendar entry: {ex.Message}");
                        }
                    }
                }

                // PASO 4: Re-subir fotos existentes que se mantienen + nuevas fotos
                if (photosToKeep.Any() || (model.NewPhotos != null && model.NewPhotos.Any()))
                {
                    // Re-subir fotos existentes que se mantienen
                    foreach (var photoUrl in photosToKeep)
                    {
                        try
                        {
                            using var httpClient = new System.Net.Http.HttpClient();
                            var photoBytes = await httpClient.GetByteArrayAsync(photoUrl);
                            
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
                            Console.WriteLine($"[ProviderMachinesController.Edit POST] Error re-uploading photo {photoUrl}: {ex.Message}");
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
                                Console.WriteLine($"[ProviderMachinesController.Edit POST] Error uploading new photo: {ex.Message}");
                            }
                        }
                    }
                }

                TempData["Success"] = "La máquina fue actualizada correctamente.";
                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[ProviderMachinesController.Edit POST] Exception: {ex.Message}");
                Console.WriteLine($"[ProviderMachinesController.Edit POST] StackTrace: {ex.StackTrace}");
                ModelState.AddModelError("", $"Error al actualizar: {ex.Message}");
                
                // Recargar fotos existentes en caso de error
                try
                {
                    var token = HttpContext.Session.GetString("JWToken");
                    var originalMachine = await _apiClient.GetMachineByIdAsync(model.Id, token);
                    if (originalMachine != null)
                    {
                        model.ExistingPhotos = originalMachine.Photos ?? new List<string>();
                    }
                }
                catch { }
                
                return View(model);
            }
        }

        public async Task<IActionResult> Delete(string id)
        {
            var auth = ValidateProvider();
            if (auth != null) return auth;

            try
            {
                await _apiClient.DeleteAsync($"/api/provider/machines/{id}");
            }
            catch { }
            return RedirectToAction(nameof(Index));
        }
        [HttpPost]
        public async Task<IActionResult> BlockDates(string id, DateTime start, DateTime end)
        {
            var auth = ValidateProvider();
            if (auth != null) return auth;

            try
            {
                await _apiClient.PostAsync($"/api/provider/machines/{id}/calendar", new { Start = start, End = end });
            }
            catch { }
            return RedirectToAction(nameof(Edit), new { id });
        }

        [HttpPost]
        public async Task<IActionResult> UnblockDates(string id, string entryId)
        {
            var auth = ValidateProvider();
            if (auth != null) return auth;

            try
            {
                await _apiClient.DeleteAsync($"/api/provider/machines/{id}/calendar/{entryId}");
            }
            catch { }
            return RedirectToAction(nameof(Edit), new { id });
        }
    }
}
