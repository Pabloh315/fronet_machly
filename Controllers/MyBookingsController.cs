using Machly.Web.Services;
using Machly.Web.ViewModels;
using Microsoft.AspNetCore.Mvc;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Linq;

namespace Machly.Web.Controllers
{
    public class MyBookingsController : Controller
    {
        private readonly IApiClient _apiClient;

        public MyBookingsController(IApiClient apiClient)
        {
            _apiClient = apiClient;
        }

        public async Task<IActionResult> Index()
        {
            if (HttpContext.Session.GetString("JWToken") == null) return RedirectToAction("Login", "Account");

            try
            {
                var token = HttpContext.Session.GetString("JWToken");
                var reservations = await _apiClient.GetMyReservationsAsync(token);
                
                // Convertir ReservationDto a BookingViewModel
                var bookings = new List<BookingViewModel>();
                var userId = HttpContext.Session.GetString("UserId");
                foreach (var res in reservations ?? new List<ReservationDto>())
                {
                    try
                    {
                        var machine = await _apiClient.GetAsync<MachineViewModel>($"/api/machines/{res.MachineId}");
                        
                        // Obtener información del proveedor
                        string providerName = "Proveedor";
                        string providerId = "";
                        try
                        {
                            if (machine != null && !string.IsNullOrEmpty(machine.ProviderId))
                            {
                                providerId = machine.ProviderId;
                                var provider = await _apiClient.GetAsync<UserViewModel>($"/api/users/{machine.ProviderId}");
                                if (provider != null)
                                {
                                    providerName = $"{provider.Name} {provider.Lastname}".Trim();
                                }
                            }
                        }
                        catch { }

                        // Obtener información del renter
                        string renterName = "Usuario";
                        try
                        {
                            var renter = await _apiClient.GetAsync<UserViewModel>($"/api/users/{res.UserId}");
                            if (renter != null)
                            {
                                renterName = $"{renter.Name} {renter.Lastname}".Trim();
                            }
                        }
                        catch { }

                        bookings.Add(new BookingViewModel
                        {
                            Id = res.Id,
                            MachineId = res.MachineId,
                            MachineTitle = machine?.Title ?? "Máquina",
                            MachinePhoto = machine?.Photos?.FirstOrDefault() ?? "",
                            RenterId = res.UserId,
                            RenterName = renterName,
                            ProviderId = providerId,
                            ProviderName = providerName,
                            StartDate = res.StartDate,
                            EndDate = res.EndDate,
                            Status = res.Status,
                            TotalPrice = res.TotalPrice,
                            CreatedAt = res.CreatedAt
                        });
                    }
                    catch { }
                }
                
                return View(bookings);
            }
            catch
            {
                return View(new List<BookingViewModel>());
            }
        }

        public async Task<IActionResult> Details(string id)
        {
            if (HttpContext.Session.GetString("JWToken") == null) return RedirectToAction("Login", "Account");

            try
            {
                var booking = await _apiClient.GetAsync<BookingViewModel>($"/api/bookings/{id}");
                return View(booking);
            }
            catch
            {
                return NotFound();
            }
        }

        [HttpPost]
        public async Task<IActionResult> Create(CreateBookingViewModel model)
        {
            if (HttpContext.Session.GetString("JWToken") == null) return RedirectToAction("Login", "Account");

            try
            {
                // API expects CreateBookingDto: MachineId, Start, End, Quantity
                var createDto = new 
                {
                    MachineId = model.MachineId,
                    Start = model.Start,
                    End = model.End,
                    Quantity = model.Quantity
                };

                await _apiClient.PostAsync("/api/Bookings", createDto);
                return RedirectToAction(nameof(Index));
            }
            catch
            {
                // Handle error (e.g. redirect back to machine details with error)
                return RedirectToAction("Details", "Machines", new { id = model.MachineId });
            }
        }
        [HttpPost]
        public async Task<IActionResult> CheckIn(string id, string notes, List<IFormFile> photos)
        {
            try
            {
                using (var content = new MultipartFormDataContent())
                {
                    if (notes != null) content.Add(new StringContent(notes), "notes");
                    
                    if (photos != null)
                    {
                        foreach (var file in photos)
                        {
                            var fileContent = new StreamContent(file.OpenReadStream());
                            fileContent.Headers.ContentType = new MediaTypeHeaderValue(file.ContentType);
                            content.Add(fileContent, "photos", file.FileName);
                        }
                    }

                    await _apiClient.PostMultipartAsync<object>($"/api/Bookings/{id}/checkin", content);
                }
            }
            catch { }
            return RedirectToAction(nameof(Details), new { id });
        }

        [HttpPost]
        public async Task<IActionResult> CheckOut(string id, string notes, List<IFormFile> photos)
        {
            try
            {
                using (var content = new MultipartFormDataContent())
                {
                    if (notes != null) content.Add(new StringContent(notes), "notes");

                    if (photos != null)
                    {
                        foreach (var file in photos)
                        {
                            var fileContent = new StreamContent(file.OpenReadStream());
                            fileContent.Headers.ContentType = new MediaTypeHeaderValue(file.ContentType);
                            content.Add(fileContent, "photos", file.FileName);
                        }
                    }

                    await _apiClient.PostMultipartAsync<object>($"/api/Bookings/{id}/checkout", content);
                }
            }
            catch { }
            return RedirectToAction(nameof(Details), new { id });
        }
    }
}
