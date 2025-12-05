using Machly.Web.Services;
using Machly.Web.ViewModels;
using Microsoft.AspNetCore.Mvc;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Linq;
using System;

using Machly.Web.Enums;

namespace Machly.Web.Controllers
{
    public class MachinesController : Controller
    {
        private readonly IApiClient _apiClient;

        public MachinesController(IApiClient apiClient)
        {
            _apiClient = apiClient;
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

        public async Task<IActionResult> Index(double? lat, double? lng, double? radius, int? category)
        {
            // Build query string - solo agregar parámetros si tienen valor
            var queryParams = new List<string>();
            if (lat.HasValue) queryParams.Add($"lat={lat}");
            if (lng.HasValue) queryParams.Add($"lng={lng}");
            if (radius.HasValue) queryParams.Add($"radius={radius}");
            // La API espera category como número (0, 1, 2), no como string
            if (category.HasValue) queryParams.Add($"category={category.Value}");

            var queryString = queryParams.Count > 0 ? "?" + string.Join("&", queryParams) : "";

            List<MachineViewModel> machines = new List<MachineViewModel>();
            
            try 
            {
                // Cargar todas las máquinas por defecto (sin filtros)
                machines = await _apiClient.GetAsync<List<MachineViewModel>>($"/api/machines{queryString}") ?? new List<MachineViewModel>();
                
                // Filtrar máquinas antiguas (que fueron reemplazadas por versiones nuevas)
                if (machines != null && machines.Any())
                {
                    // Obtener mapeo de máquinas antiguas a nuevas desde sesión (si está disponible)
                    var oldToNewMapping = HttpContext.Session?.GetString("MachineOldToNewMapping") ?? "{}";
                    var mappingDict = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(oldToNewMapping) ?? new Dictionary<string, string>();
                    var oldMachineIds = mappingDict.Keys.ToHashSet();
                    
                    // Filtrar máquinas que están en el mapeo (son antiguas y fueron reemplazadas)
                    machines = machines.Where(m => !oldMachineIds.Contains(m.Id)).ToList();
                    
                    // También filtrar máquinas con "OLD_" en el título por si acaso
                    machines = machines.Where(m => !m.Title.StartsWith("OLD_", StringComparison.OrdinalIgnoreCase)).ToList();
                }
                
                if (machines.Any())
                {
                    // Enriquecer con nombres de proveedores (con manejo robusto de errores)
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
            }
            catch
            {
                // Log error pero continuar con lista vacía
                // En producción, podrías loggear esto
            }
            
            // Obtener todas las categorías únicas de las máquinas para el filtro
            var allCategories = new List<string>();
            try
            {
                // Cargar todas las máquinas sin filtro para obtener todas las categorías disponibles
                var allMachines = await _apiClient.GetAsync<List<MachineViewModel>>("/api/machines") ?? new List<MachineViewModel>();
                // Filtrar máquinas antiguas
                if (allMachines != null && allMachines.Any())
                {
                    var oldToNewMapping = HttpContext.Session?.GetString("MachineOldToNewMapping") ?? "{}";
                    var mappingDict = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(oldToNewMapping) ?? new Dictionary<string, string>();
                    var oldMachineIds = mappingDict.Keys.ToHashSet();
                    allMachines = allMachines.Where(m => !oldMachineIds.Contains(m.Id) && !m.Title.StartsWith("OLD_", StringComparison.OrdinalIgnoreCase)).ToList();
                }
                allCategories = allMachines
                    .Where(m => !string.IsNullOrEmpty(m.Category))
                    .Select(m => m.Category)
                    .Distinct()
                    .OrderBy(c => c)
                    .ToList();
            }
            catch
            {
                // Si falla, usar categorías por defecto del enum
                allCategories = Enum.GetNames(typeof(MachineCategory)).ToList();
            }
            
            // Si no hay categorías, usar las del enum
            if (!allCategories.Any())
            {
                allCategories = Enum.GetNames(typeof(MachineCategory)).ToList();
            }
            
            ViewBag.Categories = allCategories;
            ViewBag.SelectedCategory = category.HasValue ? category.Value.ToString() : "";
            ViewBag.AllMachines = machines; // Para debugging
            
            return View(machines);
        }

        public async Task<IActionResult> Details(string id)
        {
            try
            {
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
                    catch
                    {
                        machine.ProviderName = "Proveedor";
                    }
                }
                
                // Fetch reviews
                try 
                {
                    var reviews = await _apiClient.GetAsync<List<ReviewViewModel>>($"/api/machines/{id}/reviews");
                    if (reviews != null) machine.Reviews = reviews;
                }
                catch { }

                // Fetch unavailable dates (reservations)
                List<ReservationDto> unavailableDates = new List<ReservationDto>();
                try
                {
                    var token = HttpContext.Session.GetString("JWToken");
                    if (!string.IsNullOrEmpty(token))
                    {
                        unavailableDates = await _apiClient.GetMachineReservationsAsync(id, token);
                    }
                }
                catch { }

                ViewBag.UnavailableDates = unavailableDates;
                
                // Obtener disponibilidad desde el calendario de la API
                DateTime? availableFrom = null;
                DateTime? availableTo = null;
                bool hasCalendar = false;
                
                try
                {
                    var token = HttpContext.Session.GetString("JWToken");
                    if (!string.IsNullOrEmpty(token))
                    {
                        var calendarEntries = await _apiClient.GetMachineCalendarAsync(id, token);
                        if (calendarEntries != null && calendarEntries.Any())
                        {
                            hasCalendar = true;
                            // Obtener el rango del primer bloque (asumiendo que hay un solo bloque de disponibilidad)
                            var firstEntry = calendarEntries.First();
                            availableFrom = firstEntry.Start;
                            availableTo = firstEntry.End;
                            Console.WriteLine($"[MachinesController.Details] Loaded calendar dates: {availableFrom} - {availableTo}");
                        }
                        else
                        {
                            Console.WriteLine($"[MachinesController.Details] Calendar is empty for machine {id}");
                        }
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[MachinesController.Details] Error getting calendar: {ex.Message}");
                }
                
                ViewBag.AvailableFrom = availableFrom;
                ViewBag.AvailableTo = availableTo;
                ViewBag.HasAvailability = availableFrom.HasValue && availableTo.HasValue;
                ViewBag.HasCalendar = hasCalendar;

                return View(machine);
            }
            catch
            {
                return NotFound();
            }
        }

        /// <summary>
        /// Valida si las fechas del usuario se solapan con algún rango ocupado del calendario.
        /// Fórmula: (userStart < bookedEnd) AND (userEnd > bookedStart) => FECHA NO DISPONIBLE
        /// </summary>
        private bool HasDateOverlap(DateTime userStart, DateTime userEnd, List<CalendarEntryViewModel>? occupiedRanges)
        {
            if (occupiedRanges == null || occupiedRanges.Count == 0)
            {
                return false; // No hay rangos ocupados, las fechas están disponibles
            }

            foreach (var occupiedRange in occupiedRanges)
            {
                // Convertir a UTC para comparación correcta
                var bookedStart = occupiedRange.Start.ToUniversalTime();
                var bookedEnd = occupiedRange.End.ToUniversalTime();
                var userStartUtc = userStart.ToUniversalTime();
                var userEndUtc = userEnd.ToUniversalTime();

                // Verificar solapamiento: (userStart < bookedEnd) AND (userEnd > bookedStart)
                if (userStartUtc < bookedEnd && userEndUtc > bookedStart)
                {
                    Console.WriteLine($"[HasDateOverlap] Overlap detected: User [{userStartUtc:o}] to [{userEndUtc:o}] overlaps with Booked [{bookedStart:o}] to [{bookedEnd:o}]");
                    return true; // Hay solapamiento
                }
            }

            return false; // No hay solapamiento
        }

        [HttpPost]
        public async Task<IActionResult> Reserve(string id, DateTime startDate, DateTime endDate)
        {
            var token = HttpContext.Session.GetString("JWToken");
            if (string.IsNullOrEmpty(token))
            {
                TempData["Error"] = "Debes iniciar sesión para realizar una reserva.";
                return RedirectToAction("Details", new { id });
            }

            try
            {
                // Validación básica de fechas
                if (endDate <= startDate)
                {
                    TempData["Error"] = "La fecha de fin debe ser posterior a la fecha de inicio.";
                    return RedirectToAction("Details", new { id });
                }

                // PASO 1: Obtener el calendario de rangos OCUPADOS desde GET /api/machines/{id}/calendar
                List<CalendarEntryViewModel> occupiedRanges = new List<CalendarEntryViewModel>();
                try
                {
                    occupiedRanges = await _apiClient.GetMachineCalendarAsync(id, token);
                    Console.WriteLine($"[MachinesController.Reserve] Retrieved {occupiedRanges?.Count ?? 0} occupied ranges from calendar");
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[MachinesController.Reserve] Error getting calendar: {ex.Message}");
                    // Continuar con la reserva si no se puede obtener el calendario
                    // La API validará en el backend
                }

                // PASO 2: Validar solapamientos antes de enviar el POST
                if (HasDateOverlap(startDate, endDate, occupiedRanges))
                {
                    TempData["Error"] = "Las fechas seleccionadas se solapan con un período ya reservado. Por favor, selecciona otras fechas.";
                    return RedirectToAction("Details", new { id });
                }

                // PASO 3: Construir el body exacto para POST /api/Bookings
                // Formato ISO UTC: yyyy-MM-ddTHH:mm:ss.000Z
                var startUtc = startDate.ToUniversalTime();
                var endUtc = endDate.ToUniversalTime();
                var startIso = startUtc.ToString("yyyy-MM-ddTHH:mm:ss.000Z");
                var endIso = endUtc.ToString("yyyy-MM-ddTHH:mm:ss.000Z");

                var bookingRequest = new
                {
                    machineId = id,
                    start = startIso,
                    end = endIso,
                    quantity = 1
                };

                // PASO 4: Enviar POST a /api/Bookings
                var configuration = HttpContext.RequestServices.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>();
                var baseAddress = configuration["ApiSettings:BaseUrl"];
                
                using (var httpClient = new System.Net.Http.HttpClient())
                {
                    if (!string.IsNullOrEmpty(baseAddress))
                    {
                        httpClient.BaseAddress = new Uri(baseAddress);
                    }
                    
                    httpClient.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
                    
                    // Serializar con camelCase
                    var jsonOptions = new System.Text.Json.JsonSerializerOptions
                    {
                        PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase,
                        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
                    };
                    
                    var json = System.Text.Json.JsonSerializer.Serialize(bookingRequest, jsonOptions);
                    var jsonContent = new System.Net.Http.StringContent(json, System.Text.Encoding.UTF8, "application/json");
                    
                    Console.WriteLine($"[MachinesController.Reserve] Sending POST to /api/Bookings");
                    Console.WriteLine($"[MachinesController.Reserve] JSON: {json}");
                    
                    var response = await httpClient.PostAsync("/api/Bookings", jsonContent);
                    var responseContent = await response.Content.ReadAsStringAsync();
                    
                    if (response.IsSuccessStatusCode)
                    {
                        // 200 OK - Reserva creada correctamente
                        Console.WriteLine($"[MachinesController.Reserve] Reservation created successfully: {responseContent}");
                        TempData["Success"] = "Reserva creada correctamente.";
                        return RedirectToAction("Details", new { id });
                    }
                    else if (response.StatusCode == System.Net.HttpStatusCode.BadRequest)
                    {
                        // 400 BadRequest - Extraer mensaje específico de la API
                        Console.WriteLine($"[MachinesController.Reserve] 400 BadRequest: {responseContent}");
                        
                        string errorMessage = "La API rechazó la reserva. Intenta nuevamente o contacta soporte.";
                        
                        // Intentar extraer el mensaje específico de la API
                        try
                        {
                            var errorObj = System.Text.Json.JsonSerializer.Deserialize<System.Text.Json.JsonElement>(responseContent);
                            if (errorObj.TryGetProperty("message", out var message))
                            {
                                var messageText = message.GetString();
                                if (!string.IsNullOrEmpty(messageText))
                                {
                                    errorMessage = messageText;
                                    // Si el mensaje contiene "Machine is not available", mostrarlo tal cual
                                    if (messageText.Contains("Machine is not available", StringComparison.OrdinalIgnoreCase) ||
                                        messageText.Contains("not available for selected dates", StringComparison.OrdinalIgnoreCase))
                                    {
                                        errorMessage = messageText;
                                    }
                                }
                            }
                            else if (errorObj.TryGetProperty("error", out var error))
                            {
                                var errorText = error.GetString();
                                if (!string.IsNullOrEmpty(errorText))
                                {
                                    errorMessage = errorText;
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine($"[MachinesController.Reserve] Error parsing error response: {ex.Message}");
                        }
                        
                        TempData["Error"] = errorMessage;
                        return RedirectToAction("Details", new { id });
                    }
                    else if (response.StatusCode == System.Net.HttpStatusCode.Forbidden)
                    {
                        // 403 Forbidden - Usuario no tiene permisos
                        Console.WriteLine($"[MachinesController.Reserve] 403 Forbidden: {responseContent}");
                        TempData["Error"] = "No tienes permisos para realizar esta reserva. Asegúrate de tener el rol RENTER.";
                        return RedirectToAction("Details", new { id });
                    }
                    else
                    {
                        // Otros errores
                        Console.WriteLine($"[MachinesController.Reserve] Error {response.StatusCode}: {responseContent}");
                        TempData["Error"] = "No se pudo crear la reserva. La API indicó un error.";
                        return RedirectToAction("Details", new { id });
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[MachinesController.Reserve] Exception: {ex.Message}");
                Console.WriteLine($"[MachinesController.Reserve] StackTrace: {ex.StackTrace}");
                TempData["Error"] = "Ocurrió un error al crear la reserva. Por favor, intenta nuevamente.";
                return RedirectToAction("Details", new { id });
            }
        }
        [HttpGet]
        public async Task<IActionResult> CheckAvailability(string machineId, DateTime start, DateTime end)
        {
            try
            {
                // GET /api/machines/disponibilidad?machineId=...&start=...&end=...
                // API returns boolean or object? Spec says "Verifica disponibilidad". 
                // Let's assume it returns 200 OK if available, or boolean.
                // Spec doesn't specify response body for this GET, but usually it returns true/false.
                // Let's assume it returns a boolean.
                var isAvailable = await _apiClient.GetAsync<bool>($"/api/machines/disponibilidad?machineId={machineId}&start={start:s}&end={end:s}");
                return Json(new { available = isAvailable });
            }
            catch
            {
                return Json(new { available = false });
            }
        }

        [HttpGet]
        public IActionResult ReservationSuccess()
        {
            return View();
        }

    }
}
