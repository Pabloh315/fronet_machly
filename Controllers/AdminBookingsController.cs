using Machly.Web.Services;
using Machly.Web.ViewModels;
using Machly.Web.Enums;
using Microsoft.AspNetCore.Mvc;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Linq;
using System;

namespace Machly.Web.Controllers
{
    public class AdminBookingsController : Controller
    {
        private readonly IApiClient _apiClient;

        public AdminBookingsController(IApiClient apiClient)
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

        public async Task<IActionResult> Index(int? status, string? providerId, string? machineId)
        {
            var auth = ValidateAdmin();
            if (auth != null) return auth;

            try
            {
                var token = HttpContext.Session.GetString("JWToken");
                var reservations = await _apiClient.GetAllReservationsAsync(token);

                // Convertir ReservationDto a BookingViewModel para la vista
                var bookings = new List<BookingViewModel>();
                foreach (var res in reservations ?? new List<ReservationDto>())
                {
                    try
                    {
                        // Obtener información de la máquina
                        var machine = await _apiClient.GetAsync<MachineViewModel>($"/api/machines/{res.MachineId}");
                        
                        // Obtener información del proveedor
                        string providerName = "Proveedor";
                        try
                        {
                            var provider = await _apiClient.GetAsync<UserViewModel>($"/api/users/{machine.ProviderId}");
                            if (provider != null)
                            {
                                providerName = $"{provider.Name} {provider.Lastname}".Trim();
                            }
                        }
                        catch { }

                        // Obtener información del cliente (renter)
                        string renterName = "Cliente";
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
                            ProviderId = machine?.ProviderId ?? "",
                            ProviderName = providerName,
                            StartDate = res.StartDate,
                            EndDate = res.EndDate,
                            Status = res.Status,
                            TotalPrice = res.TotalPrice,
                            CreatedAt = res.CreatedAt
                        });
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"[AdminBookingsController] Error processing reservation {res.Id}: {ex.Message}");
                    }
                }

                // Aplicar filtros
                if (status.HasValue)
                {
                    bookings = bookings.Where(b => b.Status == status.Value).ToList();
                }
                if (!string.IsNullOrEmpty(providerId))
                {
                    bookings = bookings.Where(b => b.ProviderId == providerId).ToList();
                }
                if (!string.IsNullOrEmpty(machineId))
                {
                    bookings = bookings.Where(b => b.MachineId == machineId).ToList();
                }

                // Obtener lista de proveedores para el filtro
                try
                {
                    var providers = await _apiClient.GetAsync<List<UserViewModel>>("/api/admin/users") ?? new List<UserViewModel>();
                    ViewBag.Providers = providers.Where(u => u.Role == "Provider" || u.Role == "1").ToList();
                }
                catch
                {
                    ViewBag.Providers = new List<UserViewModel>();
                }

                ViewBag.SelectedStatus = status.HasValue ? (int?)status.Value : null;
                ViewBag.SelectedProviderId = providerId;
                ViewBag.SelectedMachineId = machineId;

                return View(bookings.OrderByDescending(b => b.CreatedAt).ToList());
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[AdminBookingsController.Index] Exception: {ex.Message}");
                return View(new List<BookingViewModel>());
            }
        }

        [HttpPost]
        public async Task<IActionResult> UpdateStatus(string id, int? newStatus)
        {
            var auth = ValidateAdmin();
            if (auth != null) return auth;

            if (!newStatus.HasValue)
            {
                TempData["Error"] = "Estado no válido.";
                return RedirectToAction("Index");
            }

            try
            {
                var token = HttpContext.Session.GetString("JWToken");
                var success = await _apiClient.UpdateReservationStatusAsync(id, newStatus.Value, token);

                if (success)
                {
                    TempData["Success"] = $"Estado de la reserva actualizado a {((BookingStatus)newStatus)}.";
                }
                else
                {
                    TempData["Error"] = "No se pudo actualizar el estado de la reserva.";
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[AdminBookingsController.UpdateStatus] Exception: {ex.Message}");
                TempData["Error"] = "Ocurrió un error al actualizar el estado.";
            }

            return RedirectToAction("Index");
        }

        [HttpPost]
        public async Task<IActionResult> Cancel(string id)
        {
            var auth = ValidateAdmin();
            if (auth != null) return auth;

            try
            {
                var token = HttpContext.Session.GetString("JWToken");
                var success = await _apiClient.CancelReservationAsync(id, token);

                if (success)
                {
                    TempData["Success"] = "Reserva cancelada exitosamente.";
                }
                else
                {
                    TempData["Error"] = "No se pudo cancelar la reserva.";
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[AdminBookingsController.Cancel] Exception: {ex.Message}");
                TempData["Error"] = "Ocurrió un error al cancelar la reserva.";
            }

            return RedirectToAction("Index");
        }
    }
}
