using System.Threading.Tasks;
using System.Collections.Generic;
using System.Net.Http;

namespace Machly.Web.Services
{
    public interface IApiClient
    {
        // Generic GET
        Task<T> GetAsync<T>(string endpoint);
        
        // Generic POST/PUT/DELETE
        Task<T> PostAsync<T>(string endpoint, object data);
        Task PostAsync(string endpoint, object data);
        Task<T> PostMultipartAsync<T>(string endpoint, MultipartFormDataContent content);
        Task<T> PutAsync<T>(string endpoint, object data);
        Task PutAsync(string endpoint, object data);
        Task DeleteAsync(string endpoint);
        
        // Specific method for getting provider's machines
        Task<List<ViewModels.MachineViewModel>> GetMyMachinesAsync(string token);
        
        // Methods for admin machine editing
        Task<ViewModels.MachineViewModel?> GetMachineByIdAsync(string id, string token);
        Task<bool> UpdateMachineAsync(string id, object dto, string token);
        
        // Methods for photo management
        Task<bool> UploadPhotoAsync(string machineId, Microsoft.AspNetCore.Http.IFormFile file, string token);
        Task<bool> DeletePhotoAsync(string machineId, string photoUrl, string token);
        Task<bool> SetMainPhotoAsync(string machineId, string photoUrl, string token);
        
        // Methods for bookings/reservations
        Task<List<ViewModels.ReservationDto>> GetMyReservationsAsync(string token);
        Task<List<ViewModels.ReservationDto>> GetProviderReservationsAsync(string token);
        Task<List<ViewModels.ReservationDto>> GetAllReservationsAsync(string token);
        Task<List<ViewModels.ReservationDto>> GetMachineReservationsAsync(string machineId, string token);
        Task<bool> CreateReservationAsync(ViewModels.CreateReservationDto dto, string token);
        Task<bool> UpdateReservationStatusAsync(string id, int newStatus, string token);
        Task<bool> CancelReservationAsync(string id, string token);
        
        // Method for updating user role
        Task<string?> UpdateUserRoleAsync(string userId, int newRole);
        
        // Method for calendar management
        Task<List<ViewModels.CalendarEntryViewModel>> GetMachineCalendarAsync(string machineId, string token);
    }
}
