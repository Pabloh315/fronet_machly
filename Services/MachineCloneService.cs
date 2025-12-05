using Machly.Web.ViewModels;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;

namespace Machly.Web.Services
{
    public class MachineCloneService
    {
        private readonly IApiClient _apiClient;
        private readonly HttpClient _httpClient;
        private readonly string _baseUrl;

        public MachineCloneService(IApiClient apiClient, HttpClient httpClient, Microsoft.Extensions.Configuration.IConfiguration configuration)
        {
            _apiClient = apiClient;
            _httpClient = httpClient;
            _baseUrl = configuration["ApiSettings:BaseUrl"] ?? "";
            if (!string.IsNullOrEmpty(_baseUrl) && !_httpClient.BaseAddress?.ToString().Contains(_baseUrl) == true)
            {
                _httpClient.BaseAddress = new Uri(_baseUrl);
            }
        }

        /// <summary>
        /// Clona una máquina con los datos editados, replicando disponibilidad y fotos
        /// </summary>
        public async Task<CloneResult> CloneMachineAsync(
            string oldMachineId,
            CreateMachineViewModel editedModel,
            string token)
        {
            var result = new CloneResult { Success = false };

            try
            {
                Console.WriteLine($"[MachineCloneService] Starting clone process for machine {oldMachineId}");

                // PASO 1: Obtener datos originales
                var originalMachine = await _apiClient.GetMachineByIdAsync(oldMachineId, token);
                if (originalMachine == null)
                {
                    result.ErrorMessage = "No se pudo cargar la máquina original.";
                    return result;
                }

                // PASO 2: Crear nueva máquina con datos editados
                var newMachineId = await CreateNewMachineAsync(editedModel, token);
                if (string.IsNullOrEmpty(newMachineId))
                {
                    result.ErrorMessage = "No se pudo crear la nueva máquina.";
                    return result;
                }

                result.NewMachineId = newMachineId;
                Console.WriteLine($"[MachineCloneService] New machine created: {newMachineId}");

                // PASO 3: Replicar disponibilidad (calendar)
                await ReplicateCalendarAsync(oldMachineId, newMachineId, token);

                // PASO 4: Replicar fotos
                await ReplicatePhotosAsync(originalMachine, editedModel, newMachineId, token);

                // PASO 5: Renombrar máquina antigua (solo en frontend, agregando "OLD_" al título)
                // Esto se hace al mostrar las máquinas, no aquí

                result.Success = true;
                Console.WriteLine($"[MachineCloneService] Clone process completed successfully");
                return result;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[MachineCloneService] Error: {ex.Message}");
                result.ErrorMessage = $"Error durante la clonación: {ex.Message}";
                return result;
            }
        }

        private async Task<string?> CreateNewMachineAsync(CreateMachineViewModel model, string token)
        {
            try
            {
                // Convertir Category a int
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

                // Función helper para convertir decimales
                decimal FixDecimal(decimal? value) => value ?? 0;
                double FixDouble(double? value) => value ?? 0;

                // Construir DTO para crear máquina
                // NO incluir AvailableFrom y AvailableTo porque la API no los acepta
                var createDto = new
                {
                    Title = model.Title?.Trim() ?? string.Empty,
                    Description = model.Description?.Trim() ?? string.Empty,
                    Category = categoryNumber,
                    CategoryData = new
                    {
                        Hectareas = FixDouble(model.CategoryData?.Hectareas),
                        Toneladas = FixDouble(model.CategoryData?.Toneladas),
                        Kilometros = FixDouble(model.CategoryData?.Kilometros),
                        TarifaBase = FixDecimal(model.CategoryData?.TarifaBase),
                        TarifaOperador = FixDecimal(model.CategoryData?.TarifaOperador),
                        WithOperator = model.CategoryData?.WithOperator ?? false
                    },
                    Location = new
                    {
                        Latitude = model.Location?.Latitude ?? 0,
                        Longitude = model.Location?.Longitude ?? 0
                    }
                };

                // Serializar con PascalCase
                var jsonOptions = new JsonSerializerOptions
                {
                    PropertyNamingPolicy = null, // Mantener PascalCase
                    DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
                    WriteIndented = true
                };

                var json = JsonSerializer.Serialize(createDto, jsonOptions);
                var jsonContent = new StringContent(json, Encoding.UTF8, "application/json");

                // Enviar POST a /api/provider/machines
                var request = new HttpRequestMessage(HttpMethod.Post, "/api/provider/machines");
                request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
                request.Content = jsonContent;

                var response = await _httpClient.SendAsync(request);

                if (!response.IsSuccessStatusCode)
                {
                    var errorContent = await response.Content.ReadAsStringAsync();
                    Console.WriteLine($"[MachineCloneService] Error creating machine: {errorContent}");
                    return null;
                }

                // Leer respuesta para obtener el ID
                var responseContent = await response.Content.ReadAsStringAsync();
                try
                {
                    var responseObj = JsonSerializer.Deserialize<JsonElement>(responseContent);
                    if (responseObj.TryGetProperty("id", out var idElement))
                    {
                        return idElement.GetString();
                    }
                    else if (responseObj.TryGetProperty("machineId", out var machineIdElement))
                    {
                        return machineIdElement.GetString();
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[MachineCloneService] Error parsing response: {ex.Message}");
                }

                return null;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[MachineCloneService] Exception creating machine: {ex.Message}");
                return null;
            }
        }

        private async Task ReplicateCalendarAsync(string oldMachineId, string newMachineId, string token)
        {
            try
            {
                Console.WriteLine($"[MachineCloneService] Replicating calendar from {oldMachineId} to {newMachineId}");

                // Obtener entradas del calendario de la máquina antigua
                var calendarEntries = await GetCalendarEntriesAsync(oldMachineId, token);
                if (calendarEntries == null || !calendarEntries.Any())
                {
                    Console.WriteLine($"[MachineCloneService] No calendar entries to replicate");
                    return;
                }

                // Replicar cada entrada en la nueva máquina
                foreach (var entry in calendarEntries)
                {
                    try
                    {
                        // El DTO debe tener "start" y "end" en minúsculas según BlockDatesDto
                        // ApiClient.PostAsync serializa con camelCase por defecto, así que usamos minúsculas
                        await _apiClient.PostAsync($"/api/provider/machines/{newMachineId}/calendar", new
                        {
                            start = entry.Start,
                            end = entry.End
                        });
                        Console.WriteLine($"[MachineCloneService] Calendar entry replicated: {entry.Start} - {entry.End}");
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"[MachineCloneService] Error replicating calendar entry: {ex.Message}");
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[MachineCloneService] Error in ReplicateCalendarAsync: {ex.Message}");
            }
        }

        private async Task<List<CalendarEntry>> GetCalendarEntriesAsync(string machineId, string token)
        {
            try
            {
                var request = new HttpRequestMessage(HttpMethod.Get, $"/api/machines/{machineId}/calendar");
                request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

                var response = await _httpClient.SendAsync(request);
                if (!response.IsSuccessStatusCode)
                {
                    Console.WriteLine($"[MachineCloneService] Error getting calendar: {response.StatusCode}");
                    return new List<CalendarEntry>();
                }

                var content = await response.Content.ReadAsStringAsync();
                var entries = JsonSerializer.Deserialize<List<CalendarEntry>>(content, new JsonSerializerOptions
                {
                    PropertyNamingPolicy = JsonNamingPolicy.CamelCase
                });

                return entries ?? new List<CalendarEntry>();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[MachineCloneService] Exception getting calendar: {ex.Message}");
                return new List<CalendarEntry>();
            }
        }

        private async Task ReplicatePhotosAsync(
            MachineViewModel originalMachine,
            CreateMachineViewModel editedModel,
            string newMachineId,
            string token)
        {
            try
            {
                Console.WriteLine($"[MachineCloneService] Replicating photos to {newMachineId}");

                // Fotos a mantener (existentes que no fueron marcadas para eliminar)
                var photosToKeep = originalMachine.Photos?
                    .Where(p => editedModel.PhotosToDelete == null || !editedModel.PhotosToDelete.Contains(p))
                    .ToList() ?? new List<string>();

                // Re-subir fotos existentes que se mantienen
                foreach (var photoUrl in photosToKeep)
                {
                    try
                    {
                        using var httpClient = new HttpClient();
                        var photoBytes = await httpClient.GetByteArrayAsync(photoUrl);

                        var stream = new System.IO.MemoryStream(photoBytes);
                        var fileName = System.IO.Path.GetFileName(new Uri(photoUrl).LocalPath);
                        if (string.IsNullOrEmpty(fileName)) fileName = "photo.jpg";
                        var contentType = "image/jpeg";
                        if (photoUrl.ToLower().EndsWith(".png")) contentType = "image/png";

                        var formFile = new FormFile(
                            stream, 0, photoBytes.Length, "file", fileName)
                        {
                            Headers = new HeaderDictionary(),
                            ContentType = contentType
                        };

                        await _apiClient.UploadPhotoAsync(newMachineId, formFile, token);
                        Console.WriteLine($"[MachineCloneService] Photo re-uploaded: {photoUrl}");
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"[MachineCloneService] Error re-uploading photo {photoUrl}: {ex.Message}");
                    }
                }

                // Subir fotos nuevas
                if (editedModel.NewPhotos != null && editedModel.NewPhotos.Any())
                {
                    foreach (var photo in editedModel.NewPhotos)
                    {
                        try
                        {
                            await _apiClient.UploadPhotoAsync(newMachineId, photo, token);
                            Console.WriteLine($"[MachineCloneService] New photo uploaded: {photo.FileName}");
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine($"[MachineCloneService] Error uploading new photo: {ex.Message}");
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[MachineCloneService] Error in ReplicatePhotosAsync: {ex.Message}");
            }
        }
    }

    public class CloneResult
    {
        public bool Success { get; set; }
        public string? NewMachineId { get; set; }
        public string? ErrorMessage { get; set; }
    }

    public class CalendarEntry
    {
        public DateTime Start { get; set; }
        public DateTime End { get; set; }
    }
}

