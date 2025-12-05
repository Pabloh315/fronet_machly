using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;

namespace Machly.Web.Services
{
    public class ApiClient : IApiClient
    {
        private readonly HttpClient _httpClient;
        private readonly IHttpContextAccessor _httpContextAccessor;
        private static readonly JsonSerializerOptions _jsonOptions = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
        };

        public ApiClient(HttpClient httpClient, IHttpContextAccessor httpContextAccessor, IConfiguration configuration)
        {
            _httpClient = httpClient;
            _httpContextAccessor = httpContextAccessor;
            
            var baseAddress = configuration["ApiSettings:BaseUrl"];
            if (!string.IsNullOrEmpty(baseAddress))
            {
                _httpClient.BaseAddress = new Uri(baseAddress);
            }
        }

        private void AddAuthorizationHeader()
        {
            // Limpiar headers anteriores para evitar conflictos
            if (_httpClient.DefaultRequestHeaders.Authorization != null)
            {
                _httpClient.DefaultRequestHeaders.Remove("Authorization");
            }
            
            // Solo agregar el header de autorización si hay un token
            // No lanzar excepción si no hay token, ya que algunos endpoints (login, register) no requieren token
            var token = _httpContextAccessor.HttpContext?.Session.GetString("JWToken");
            if (!string.IsNullOrEmpty(token))
            {
                _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            }
            // Si no hay token, simplemente no agregamos el header (para endpoints públicos como login)
        }

        public async Task<T> GetAsync<T>(string endpoint)
        {
            AddAuthorizationHeader();
            var response = await _httpClient.GetAsync(endpoint);
            
            if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
            {
                throw new UnauthorizedAccessException("Session expired or invalid token.");
            }

            if (!response.IsSuccessStatusCode)
            {
                var errorContent = await response.Content.ReadAsStringAsync();
                Console.WriteLine($"[ApiClient.GetAsync] Error response from {endpoint}: {response.StatusCode} - {errorContent}");
                throw new HttpRequestException($"API Error ({response.StatusCode}): {errorContent}");
            }
            
            var responseContent = await response.Content.ReadAsStringAsync();
            if (!string.IsNullOrEmpty(responseContent))
            {
                var previewLength = Math.Min(200, responseContent.Length);
                Console.WriteLine($"[ApiClient.GetAsync] Response from {endpoint}: {responseContent.Substring(0, previewLength)}...");
            }
            else
            {
                Console.WriteLine($"[ApiClient.GetAsync] Response from {endpoint}: (empty)");
            }
            
            if (string.IsNullOrWhiteSpace(responseContent))
            {
                Console.WriteLine($"[ApiClient.GetAsync] Empty response from {endpoint}");
                // Para listas, devolver lista vacía en lugar de null
                if (typeof(T).IsGenericType && typeof(T).GetGenericTypeDefinition() == typeof(List<>))
                {
                    var emptyList = Activator.CreateInstance(typeof(T));
                    if (emptyList != null)
                    {
                        return (T)emptyList;
                    }
                }
                throw new InvalidOperationException($"API returned empty response for {endpoint}");
            }
            
            try
            {
                var result = JsonSerializer.Deserialize<T>(responseContent, _jsonOptions);
                if (result == null)
                {
                    Console.WriteLine($"[ApiClient.GetAsync] Deserialization returned null for {endpoint}");
                    // Para listas, devolver lista vacía en lugar de null
                    if (typeof(T).IsGenericType && typeof(T).GetGenericTypeDefinition() == typeof(List<>))
                    {
                        var emptyList = Activator.CreateInstance(typeof(T));
                        if (emptyList != null)
                        {
                            return (T)emptyList;
                        }
                    }
                    throw new InvalidOperationException($"API returned null for {endpoint}");
                }
                return result;
            }
            catch (JsonException ex)
            {
                Console.WriteLine($"[ApiClient.GetAsync] JSON deserialization error for {endpoint}: {ex.Message}");
                Console.WriteLine($"[ApiClient.GetAsync] Response content: {responseContent}");
                throw new InvalidOperationException($"Failed to deserialize response from {endpoint}: {ex.Message}", ex);
            }
        }

        public async Task<T> PostAsync<T>(string endpoint, object data)
        {
            // No agregar token para endpoints de autenticación (login, register)
            if (!endpoint.Contains("/Auth/login") && !endpoint.Contains("/Auth/register"))
            {
                AddAuthorizationHeader();
            }
            
            var json = JsonSerializer.Serialize(data, _jsonOptions);
            var content = new StringContent(json, Encoding.UTF8, "application/json");
            
            var response = await _httpClient.PostAsync(endpoint, content);
            
            if (!response.IsSuccessStatusCode)
            {
                var errorContent = await response.Content.ReadAsStringAsync();
                
                // Para login/register, no lanzar UnauthorizedAccessException, solo HttpRequestException
                if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized && 
                    !endpoint.Contains("/Auth/login") && !endpoint.Contains("/Auth/register"))
                {
                    throw new UnauthorizedAccessException("Tu sesión ha expirado. Por favor, inicia sesión nuevamente.");
                }
                
                throw new HttpRequestException($"API Error ({response.StatusCode}): {errorContent}");
            }
            
            var responseContent = await response.Content.ReadAsStringAsync();
            return JsonSerializer.Deserialize<T>(responseContent, _jsonOptions) ?? throw new InvalidOperationException("API returned null");
        }

        public async Task PostAsync(string endpoint, object data)
        {
            // No agregar token para endpoints de autenticación (login, register)
            if (!endpoint.Contains("/Auth/login") && !endpoint.Contains("/Auth/register"))
            {
                AddAuthorizationHeader();
            }
            
            var json = JsonSerializer.Serialize(data, _jsonOptions);
            var content = new StringContent(json, Encoding.UTF8, "application/json");
            var response = await _httpClient.PostAsync(endpoint, content);
            
            if (!response.IsSuccessStatusCode)
            {
                var errorContent = await response.Content.ReadAsStringAsync();
                throw new HttpRequestException($"API Error ({response.StatusCode}): {errorContent}");
            }
        }

        public async Task<T> PostMultipartAsync<T>(string endpoint, MultipartFormDataContent content)
        {
            AddAuthorizationHeader();
            var response = await _httpClient.PostAsync(endpoint, content);
            
            if (!response.IsSuccessStatusCode)
            {
                var errorContent = await response.Content.ReadAsStringAsync();
                throw new HttpRequestException($"API Error ({response.StatusCode}): {errorContent}");
            }
            
            var responseContent = await response.Content.ReadAsStringAsync();
            return JsonSerializer.Deserialize<T>(responseContent, _jsonOptions) ?? throw new InvalidOperationException("API returned null");
        }

        public async Task<T> PutAsync<T>(string endpoint, object data)
        {
            AddAuthorizationHeader();
            var json = JsonSerializer.Serialize(data, _jsonOptions);
            var content = new StringContent(json, Encoding.UTF8, "application/json");
            var response = await _httpClient.PutAsync(endpoint, content);
            
            if (!response.IsSuccessStatusCode)
            {
                var errorContent = await response.Content.ReadAsStringAsync();
                throw new HttpRequestException($"API Error ({response.StatusCode}): {errorContent}");
            }
            
            var responseContent = await response.Content.ReadAsStringAsync();
            return JsonSerializer.Deserialize<T>(responseContent, _jsonOptions) ?? throw new InvalidOperationException("API returned null");
        }

        public async Task PutAsync(string endpoint, object data)
        {
            AddAuthorizationHeader();
            var json = JsonSerializer.Serialize(data, _jsonOptions);
            var content = new StringContent(json, Encoding.UTF8, "application/json");
            var response = await _httpClient.PutAsync(endpoint, content);
            
            if (!response.IsSuccessStatusCode)
            {
                var errorContent = await response.Content.ReadAsStringAsync();
                throw new HttpRequestException($"API Error ({response.StatusCode}): {errorContent}");
            }
        }

        public async Task DeleteAsync(string endpoint)
        {
            AddAuthorizationHeader();
            var response = await _httpClient.DeleteAsync(endpoint);
            
            if (!response.IsSuccessStatusCode)
            {
                var errorContent = await response.Content.ReadAsStringAsync();
                throw new HttpRequestException($"API Error ({response.StatusCode}): {errorContent}");
            }
        }

        public async Task<List<ViewModels.MachineViewModel>> GetMyMachinesAsync(string token)
        {
            try
            {
                // Intentar primero con /api/provider/machines (endpoint usado en creación)
                var request = new HttpRequestMessage(HttpMethod.Get, "/api/provider/machines");
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

                var response = await _httpClient.SendAsync(request);

                // Log para debugging
                Console.WriteLine($"[GetMyMachinesAsync] Endpoint: /api/provider/machines");
                Console.WriteLine($"[GetMyMachinesAsync] Status Code: {response.StatusCode}");
                Console.WriteLine($"[GetMyMachinesAsync] Token present: {!string.IsNullOrEmpty(token)}");

                if (!response.IsSuccessStatusCode)
                {
                    var errorContent = await response.Content.ReadAsStringAsync();
                    Console.WriteLine($"[GetMyMachinesAsync] Error Response: {errorContent}");
                    
                    // Si el endpoint /api/provider/machines no funciona, intentar con /api/machines/my
                    if (response.StatusCode == System.Net.HttpStatusCode.NotFound || 
                        response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
                    {
                        Console.WriteLine($"[GetMyMachinesAsync] Trying alternative endpoint: /api/machines/my");
                        return await GetMyMachinesAlternativeAsync(token);
                    }
                    
                    // Para otros errores, devolver lista vacía
                    return new List<ViewModels.MachineViewModel>();
                }

                var json = await response.Content.ReadAsStringAsync();
                Console.WriteLine($"[GetMyMachinesAsync] Response JSON length: {(json != null ? json.Length : 0)}");
                
                if (string.IsNullOrWhiteSpace(json))
                {
                    Console.WriteLine($"[GetMyMachinesAsync] Empty JSON response");
                    return new List<ViewModels.MachineViewModel>();
                }
                
                // Usar opciones de serialización que incluyan el converter para Category
                var options = new JsonSerializerOptions
                {
                    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
                };
                
                // Agregar el converter para Category (int -> string)
                options.Converters.Add(new CategoryIntToStringConverter());
                
                var machines = JsonSerializer.Deserialize<List<ViewModels.MachineViewModel>>(json, options);
                Console.WriteLine($"[GetMyMachinesAsync] Deserialized machines count: {(machines != null ? machines.Count : 0)}");
                
                if (machines != null && machines.Any())
                {
                    Console.WriteLine($"[GetMyMachinesAsync] First machine ID: {machines[0].Id}, Title: {machines[0].Title}");
                }
                
                return machines ?? new List<ViewModels.MachineViewModel>();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[GetMyMachinesAsync] Exception: {ex.Message}");
                Console.WriteLine($"[GetMyMachinesAsync] StackTrace: {ex.StackTrace}");
                return new List<ViewModels.MachineViewModel>();
            }
        }

        private async Task<List<ViewModels.MachineViewModel>> GetMyMachinesAlternativeAsync(string token)
        {
            try
            {
                // Método alternativo usando el endpoint /api/machines/my
                var request = new HttpRequestMessage(HttpMethod.Get, "/api/machines/my");
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

                var response = await _httpClient.SendAsync(request);

                Console.WriteLine($"[GetMyMachinesAlternativeAsync] Endpoint: /api/machines/my");
                Console.WriteLine($"[GetMyMachinesAlternativeAsync] Status Code: {response.StatusCode}");

                if (!response.IsSuccessStatusCode)
                {
                    var errorContent = await response.Content.ReadAsStringAsync();
                    Console.WriteLine($"[GetMyMachinesAlternativeAsync] Error Response: {errorContent}");
                    return new List<ViewModels.MachineViewModel>();
                }

                var json = await response.Content.ReadAsStringAsync();
                Console.WriteLine($"[GetMyMachinesAlternativeAsync] Response JSON length: {(json != null ? json.Length : 0)}");
                
                if (string.IsNullOrWhiteSpace(json))
                {
                    Console.WriteLine($"[GetMyMachinesAlternativeAsync] Empty JSON response");
                    return new List<ViewModels.MachineViewModel>();
                }
                
                var options = new JsonSerializerOptions
                {
                    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
                };
                
                options.Converters.Add(new CategoryIntToStringConverter());
                
                var machines = JsonSerializer.Deserialize<List<ViewModels.MachineViewModel>>(json, options);
                Console.WriteLine($"[GetMyMachinesAlternativeAsync] Deserialized machines count: {(machines != null ? machines.Count : 0)}");
                
                return machines ?? new List<ViewModels.MachineViewModel>();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[GetMyMachinesAlternativeAsync] Exception: {ex.Message}");
                return new List<ViewModels.MachineViewModel>();
            }
        }

        public async Task<ViewModels.MachineViewModel?> GetMachineByIdAsync(string id, string token)
        {
            try
            {
                var request = new HttpRequestMessage(HttpMethod.Get, $"/api/machines/{id}");
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

                var response = await _httpClient.SendAsync(request);

                if (!response.IsSuccessStatusCode)
                {
                    Console.WriteLine($"[GetMachineByIdAsync] Error: Status Code {response.StatusCode}");
                    var errorContent = await response.Content.ReadAsStringAsync();
                    Console.WriteLine($"[GetMachineByIdAsync] Error Response: {errorContent}");
                    return null;
                }

                var json = await response.Content.ReadAsStringAsync();
                
                if (string.IsNullOrWhiteSpace(json))
                {
                    Console.WriteLine($"[GetMachineByIdAsync] Empty JSON response");
                    return null;
                }
                
                // Usar opciones de serialización que incluyan el converter para Category
                var options = new JsonSerializerOptions
                {
                    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
                };
                
                // Agregar el converter para Category (int -> string)
                options.Converters.Add(new CategoryIntToStringConverter());
                
                var machine = JsonSerializer.Deserialize<ViewModels.MachineViewModel>(json, options);
                Console.WriteLine($"[GetMachineByIdAsync] Machine loaded: {machine?.Id ?? "null"}");
                
                return machine;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[GetMachineByIdAsync] Exception: {ex.Message}");
                return null;
            }
        }

        public async Task<bool> UpdateMachineAsync(string id, object dto, string token)
        {
            try
            {
                // Envolver en el wrapper "dto" como en la creación
                var payload = new { dto = dto };
                
                var jsonOptions = new JsonSerializerOptions
                {
                    PropertyNamingPolicy = null, // Mantener PascalCase exacto
                    DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.Never, // Incluir todos los campos
                    WriteIndented = true
                };
                
                var json = JsonSerializer.Serialize(payload, jsonOptions);
                
                Console.WriteLine($"[UpdateMachineAsync] Updating machine {id}");
                Console.WriteLine($"[UpdateMachineAsync] JSON: {json}");
                
                // Intentar primero con /api/machines/{id} (endpoint estándar)
                var request = new HttpRequestMessage(HttpMethod.Put, $"/api/machines/{id}");
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                request.Content = new StringContent(json, Encoding.UTF8, "application/json");

                var response = await _httpClient.SendAsync(request);
                
                Console.WriteLine($"[UpdateMachineAsync] Status Code: {response.StatusCode}");

                // Si falla con /api/machines/{id}, intentar con /api/provider/machines/{id}
                if (!response.IsSuccessStatusCode && response.StatusCode == System.Net.HttpStatusCode.NotFound)
                {
                    Console.WriteLine($"[UpdateMachineAsync] /api/machines/{id} returned 404, trying /api/provider/machines/{id}");
                    request = new HttpRequestMessage(HttpMethod.Put, $"/api/provider/machines/{id}");
                    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                    request.Content = new StringContent(json, Encoding.UTF8, "application/json");
                    response = await _httpClient.SendAsync(request);
                    Console.WriteLine($"[UpdateMachineAsync] Status Code (retry): {response.StatusCode}");
                }

                if (!response.IsSuccessStatusCode)
                {
                    var errorContent = await response.Content.ReadAsStringAsync();
                    Console.WriteLine($"[UpdateMachineAsync] Error Response: {errorContent}");
                    return false;
                }

                Console.WriteLine($"[UpdateMachineAsync] Machine updated successfully");
                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[UpdateMachineAsync] Exception: {ex.Message}");
                Console.WriteLine($"[UpdateMachineAsync] StackTrace: {ex.StackTrace}");
                return false;
            }
        }

        public async Task<bool> UploadPhotoAsync(string machineId, Microsoft.AspNetCore.Http.IFormFile file, string token)
        {
            try
            {
                using var content = new MultipartFormDataContent();
                using var stream = file.OpenReadStream();
                var fileContent = new StreamContent(stream);

                fileContent.Headers.ContentType = new MediaTypeHeaderValue(file.ContentType);
                content.Add(fileContent, "file", file.FileName);

                var request = new HttpRequestMessage(HttpMethod.Post, $"/api/machines/{machineId}/photos");
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                request.Content = content;

                var response = await _httpClient.SendAsync(request);
                
                Console.WriteLine($"[UploadPhotoAsync] Machine: {machineId}, File: {file.FileName}, Status: {response.StatusCode}");

                if (!response.IsSuccessStatusCode)
                {
                    var errorContent = await response.Content.ReadAsStringAsync();
                    Console.WriteLine($"[UploadPhotoAsync] Error: {errorContent}");
                    return false;
                }

                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[UploadPhotoAsync] Exception: {ex.Message}");
                return false;
            }
        }

        public async Task<bool> DeletePhotoAsync(string machineId, string photoUrl, string token)
        {
            try
            {
                var request = new HttpRequestMessage(
                    HttpMethod.Delete,
                    $"/api/machines/{machineId}/photos?photoUrl={Uri.EscapeDataString(photoUrl)}"
                );

                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

                var response = await _httpClient.SendAsync(request);
                
                Console.WriteLine($"[DeletePhotoAsync] Machine: {machineId}, PhotoUrl: {photoUrl}, Status: {response.StatusCode}");

                if (!response.IsSuccessStatusCode)
                {
                    var errorContent = await response.Content.ReadAsStringAsync();
                    Console.WriteLine($"[DeletePhotoAsync] Error: {errorContent}");
                    return false;
                }

                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[DeletePhotoAsync] Exception: {ex.Message}");
                return false;
            }
        }

        public async Task<bool> SetMainPhotoAsync(string machineId, string photoUrl, string token)
        {
            try
            {
                var body = JsonSerializer.Serialize(new { photoUrl });
                var request = new HttpRequestMessage(HttpMethod.Put, $"/api/machines/{machineId}/photos/main");

                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                request.Content = new StringContent(body, Encoding.UTF8, "application/json");

                var response = await _httpClient.SendAsync(request);
                
                Console.WriteLine($"[SetMainPhotoAsync] Machine: {machineId}, PhotoUrl: {photoUrl}, Status: {response.StatusCode}");

                if (!response.IsSuccessStatusCode)
                {
                    var errorContent = await response.Content.ReadAsStringAsync();
                    Console.WriteLine($"[SetMainPhotoAsync] Error: {errorContent}");
                    return false;
                }

                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[SetMainPhotoAsync] Exception: {ex.Message}");
                return false;
            }
        }

        // ========== BOOKINGS/RESERVATIONS METHODS ==========

        public async Task<List<ViewModels.ReservationDto>> GetMyReservationsAsync(string token)
        {
            try
            {
                Console.WriteLine($"[GetMyReservationsAsync] Fetching renter reservations");
                var request = new HttpRequestMessage(HttpMethod.Get, "/api/reservations/my");
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

                var response = await _httpClient.SendAsync(request);
                Console.WriteLine($"[GetMyReservationsAsync] Status Code: {response.StatusCode}");

                if (!response.IsSuccessStatusCode)
                {
                    var errorContent = await response.Content.ReadAsStringAsync();
                    Console.WriteLine($"[GetMyReservationsAsync] Error: {errorContent}");
                    return new List<ViewModels.ReservationDto>();
                }

                var json = await response.Content.ReadAsStringAsync();
                var options = new JsonSerializerOptions
                {
                    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
                };
                var reservations = JsonSerializer.Deserialize<List<ViewModels.ReservationDto>>(json, options);
                return reservations ?? new List<ViewModels.ReservationDto>();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[GetMyReservationsAsync] Exception: {ex.Message}");
                return new List<ViewModels.ReservationDto>();
            }
        }

        public async Task<List<ViewModels.ReservationDto>> GetProviderReservationsAsync(string token)
        {
            try
            {
                Console.WriteLine($"[GetProviderReservationsAsync] Fetching provider reservations");
                var request = new HttpRequestMessage(HttpMethod.Get, "/api/reservations/provider");
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

                var response = await _httpClient.SendAsync(request);
                Console.WriteLine($"[GetProviderReservationsAsync] Status Code: {response.StatusCode}");

                if (!response.IsSuccessStatusCode)
                {
                    var errorContent = await response.Content.ReadAsStringAsync();
                    Console.WriteLine($"[GetProviderReservationsAsync] Error: {errorContent}");
                    return new List<ViewModels.ReservationDto>();
                }

                var json = await response.Content.ReadAsStringAsync();
                var options = new JsonSerializerOptions
                {
                    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
                };
                var reservations = JsonSerializer.Deserialize<List<ViewModels.ReservationDto>>(json, options);
                return reservations ?? new List<ViewModels.ReservationDto>();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[GetProviderReservationsAsync] Exception: {ex.Message}");
                return new List<ViewModels.ReservationDto>();
            }
        }

        public async Task<List<ViewModels.ReservationDto>> GetAllReservationsAsync(string token)
        {
            try
            {
                Console.WriteLine($"[GetAllReservationsAsync] Fetching all reservations (admin)");
                var request = new HttpRequestMessage(HttpMethod.Get, "/api/reservations");
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

                var response = await _httpClient.SendAsync(request);
                Console.WriteLine($"[GetAllReservationsAsync] Status Code: {response.StatusCode}");

                if (!response.IsSuccessStatusCode)
                {
                    var errorContent = await response.Content.ReadAsStringAsync();
                    Console.WriteLine($"[GetAllReservationsAsync] Error: {errorContent}");
                    return new List<ViewModels.ReservationDto>();
                }

                var json = await response.Content.ReadAsStringAsync();
                var options = new JsonSerializerOptions
                {
                    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
                };
                var reservations = JsonSerializer.Deserialize<List<ViewModels.ReservationDto>>(json, options);
                return reservations ?? new List<ViewModels.ReservationDto>();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[GetAllReservationsAsync] Exception: {ex.Message}");
                return new List<ViewModels.ReservationDto>();
            }
        }

        public async Task<List<ViewModels.ReservationDto>> GetMachineReservationsAsync(string machineId, string token)
        {
            try
            {
                Console.WriteLine($"[GetMachineReservationsAsync] Fetching reservations for machine {machineId}");
                
                // El endpoint /api/reservations/machine/{id} no existe y devuelve 404
                // Por ahora, retornar lista vacía para que el sistema funcione
                var reservations = new List<ViewModels.ReservationDto>();
                
                // OPTIONAL: Intentar cargar bookings del proveedor y filtrar por machineId
                // Descomentar y ajustar si se necesita cargar reservas desde /api/provider/bookings
                /*
                try
                {
                    var request = new HttpRequestMessage(HttpMethod.Get, "/api/provider/bookings");
                    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

                    var response = await _httpClient.SendAsync(request);
                    Console.WriteLine($"[GetMachineReservationsAsync] Provider bookings Status Code: {response.StatusCode}");

                    if (response.IsSuccessStatusCode)
                    {
                        var json = await response.Content.ReadAsStringAsync();
                        var options = new JsonSerializerOptions
                        {
                            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
                        };
                        
                        var allBookings = JsonSerializer.Deserialize<List<ViewModels.BookingViewModel>>(json, options);
                        
                        if (allBookings != null)
                        {
                            // Filtrar por machineId
                            reservations = allBookings
                                .Where(x => x.MachineId == machineId)
                                .Select(b => new ViewModels.ReservationDto
                                {
                                    Id = b.Id,
                                    MachineId = b.MachineId,
                                    UserId = b.RenterId,
                                    StartDate = b.StartDate,
                                    EndDate = b.EndDate,
                                    Status = b.Status,
                                    TotalPrice = b.TotalPrice,
                                    CreatedAt = b.CreatedAt
                                })
                                .ToList();
                            
                            Console.WriteLine($"[GetMachineReservationsAsync] Found {reservations.Count} reservations for machine {machineId}");
                        }
                    }
                    else
                    {
                        Console.WriteLine($"[GetMachineReservationsAsync] Provider bookings endpoint returned {response.StatusCode}, using empty list");
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[GetMachineReservationsAsync] Error loading provider bookings: {ex.Message}");
                    // Continuar con lista vacía
                }
                */
                
                Console.WriteLine($"[GetMachineReservationsAsync] Returning empty list (endpoint /api/reservations/machine/{machineId} does not exist)");
                return reservations;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[GetMachineReservationsAsync] Exception: {ex.Message}");
                // Retornar lista vacía para que el sistema no se bloquee
                return new List<ViewModels.ReservationDto>();
            }
        }

        public async Task<bool> CreateReservationAsync(ViewModels.CreateReservationDto dto, string token)
        {
            try
            {
                // La API espera PascalCase exacto
                var payload = new
                {
                    MachineId = dto.MachineId,
                    UserId = dto.UserId,
                    StartDate = dto.StartDate,
                    EndDate = dto.EndDate
                };

                var jsonOptions = new JsonSerializerOptions
                {
                    PropertyNamingPolicy = null, // Mantener PascalCase
                    DefaultIgnoreCondition = JsonIgnoreCondition.Never,
                    WriteIndented = true
                };

                var json = JsonSerializer.Serialize(payload, jsonOptions);
                Console.WriteLine($"[CreateReservationAsync] Creating reservation");
                Console.WriteLine($"[CreateReservationAsync] JSON: {json}");

                var request = new HttpRequestMessage(HttpMethod.Post, "/api/reservations");
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                request.Content = new StringContent(json, Encoding.UTF8, "application/json");

                var response = await _httpClient.SendAsync(request);
                Console.WriteLine($"[CreateReservationAsync] Status Code: {response.StatusCode}");

                if (!response.IsSuccessStatusCode)
                {
                    var errorContent = await response.Content.ReadAsStringAsync();
                    Console.WriteLine($"[CreateReservationAsync] Error: {errorContent}");
                    return false;
                }

                Console.WriteLine($"[CreateReservationAsync] Reservation created successfully");
                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[CreateReservationAsync] Exception: {ex.Message}");
                return false;
            }
        }

        public async Task<bool> UpdateReservationStatusAsync(string id, int newStatus, string token)
        {
            try
            {
                var payload = new { status = newStatus };
                var jsonOptions = new JsonSerializerOptions
                {
                    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                    DefaultIgnoreCondition = JsonIgnoreCondition.Never
                };

                var json = JsonSerializer.Serialize(payload, jsonOptions);
                Console.WriteLine($"[UpdateReservationStatusAsync] Updating reservation {id} to status {newStatus}");

                var request = new HttpRequestMessage(HttpMethod.Patch, $"/api/reservations/{id}/status");
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                request.Content = new StringContent(json, Encoding.UTF8, "application/json");

                var response = await _httpClient.SendAsync(request);
                Console.WriteLine($"[UpdateReservationStatusAsync] Status Code: {response.StatusCode}");

                if (!response.IsSuccessStatusCode)
                {
                    var errorContent = await response.Content.ReadAsStringAsync();
                    Console.WriteLine($"[UpdateReservationStatusAsync] Error: {errorContent}");
                    return false;
                }

                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[UpdateReservationStatusAsync] Exception: {ex.Message}");
                return false;
            }
        }

        public async Task<bool> CancelReservationAsync(string id, string token)
        {
            try
            {
                Console.WriteLine($"[CancelReservationAsync] Canceling reservation {id}");
                var request = new HttpRequestMessage(HttpMethod.Patch, $"/api/reservations/{id}/cancel");
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

                var response = await _httpClient.SendAsync(request);
                Console.WriteLine($"[CancelReservationAsync] Status Code: {response.StatusCode}");

                if (!response.IsSuccessStatusCode)
                {
                    var errorContent = await response.Content.ReadAsStringAsync();
                    Console.WriteLine($"[CancelReservationAsync] Error: {errorContent}");
                    return false;
                }

                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[CancelReservationAsync] Exception: {ex.Message}");
                return false;
            }
        }

        public async Task<string?> UpdateUserRoleAsync(string userId, int newRole)
        {
            try
            {
                Console.WriteLine($"[UpdateUserRoleAsync] Updating user {userId} to role {newRole}");
                
                var token = _httpContextAccessor.HttpContext?.Session.GetString("JWToken");
                if (string.IsNullOrEmpty(token))
                {
                    Console.WriteLine($"[UpdateUserRoleAsync] No token found in session");
                    return null;
                }

                var payload = new { role = newRole };
                var jsonOptions = new JsonSerializerOptions
                {
                    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                    DefaultIgnoreCondition = JsonIgnoreCondition.Never
                };

                var json = JsonSerializer.Serialize(payload, jsonOptions);
                
                var request = new HttpRequestMessage(HttpMethod.Put, $"/api/users/{userId}/role");
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                request.Content = new StringContent(json, Encoding.UTF8, "application/json");

                var response = await _httpClient.SendAsync(request);
                Console.WriteLine($"[UpdateUserRoleAsync] Status Code: {response.StatusCode}");

                if (!response.IsSuccessStatusCode)
                {
                    var errorContent = await response.Content.ReadAsStringAsync();
                    Console.WriteLine($"[UpdateUserRoleAsync] Error: {errorContent}");
                    return null;
                }

                // Leer la respuesta para ver si devuelve un nuevo token
                var responseContent = await response.Content.ReadAsStringAsync();
                if (!string.IsNullOrWhiteSpace(responseContent))
                {
                    try
                    {
                        var jsonDoc = JsonDocument.Parse(responseContent);
                        if (jsonDoc.RootElement.TryGetProperty("token", out var tokenElement) && tokenElement.ValueKind == JsonValueKind.String)
                        {
                            var newToken = tokenElement.GetString();
                            Console.WriteLine($"[UpdateUserRoleAsync] New token received");
                            return newToken;
                        }
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"[UpdateUserRoleAsync] Error parsing response: {ex.Message}");
                    }
                }

                // Si no hay nuevo token en la respuesta, devolver null
                // El token actual seguirá siendo válido pero con el rol actualizado
                Console.WriteLine($"[UpdateUserRoleAsync] No new token in response, current token should still work");
                return null;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[UpdateUserRoleAsync] Exception: {ex.Message}");
                return null;
            }
        }

        public async Task<List<ViewModels.CalendarEntryViewModel>> GetMachineCalendarAsync(string machineId, string token)
        {
            try
            {
                Console.WriteLine($"[GetMachineCalendarAsync] Fetching calendar for machine {machineId}");
                var request = new HttpRequestMessage(HttpMethod.Get, $"/api/machines/{machineId}/calendar");
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

                var response = await _httpClient.SendAsync(request);
                Console.WriteLine($"[GetMachineCalendarAsync] Status Code: {response.StatusCode}");

                if (!response.IsSuccessStatusCode)
                {
                    var errorContent = await response.Content.ReadAsStringAsync();
                    Console.WriteLine($"[GetMachineCalendarAsync] Error: {errorContent}");
                    return new List<ViewModels.CalendarEntryViewModel>();
                }

                var json = await response.Content.ReadAsStringAsync();
                var options = new JsonSerializerOptions
                {
                    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
                };
                var entries = JsonSerializer.Deserialize<List<ViewModels.CalendarEntryViewModel>>(json, options);
                return entries ?? new List<ViewModels.CalendarEntryViewModel>();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[GetMachineCalendarAsync] Exception: {ex.Message}");
                return new List<ViewModels.CalendarEntryViewModel>();
            }
        }

        /// <summary>
        /// Crea una reserva usando POST /api/Bookings
        /// </summary>
        public async Task<System.Net.Http.HttpResponseMessage> CreateBookingAsync(string machineId, DateTime start, DateTime end, int quantity, string token)
        {
            try
            {
                // Formato ISO UTC: yyyy-MM-ddTHH:mm:ss.000Z
                var startUtc = start.ToUniversalTime();
                var endUtc = end.ToUniversalTime();
                var startIso = startUtc.ToString("yyyy-MM-ddTHH:mm:ss.000Z");
                var endIso = endUtc.ToString("yyyy-MM-ddTHH:mm:ss.000Z");

                var bookingRequest = new
                {
                    machineId = machineId,
                    start = startIso,
                    end = endIso,
                    quantity = quantity
                };

                var request = new HttpRequestMessage(HttpMethod.Post, "/api/Bookings");
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                
                var json = JsonSerializer.Serialize(bookingRequest, _jsonOptions);
                request.Content = new StringContent(json, Encoding.UTF8, "application/json");
                
                Console.WriteLine($"[CreateBookingAsync] Sending POST to /api/Bookings");
                Console.WriteLine($"[CreateBookingAsync] JSON: {json}");
                
                var response = await _httpClient.SendAsync(request);
                Console.WriteLine($"[CreateBookingAsync] Status Code: {response.StatusCode}");
                
                return response;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[CreateBookingAsync] Exception: {ex.Message}");
                throw;
            }
        }
    }
}
