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
    public class RenterBookingsController : Controller
    {
        private readonly IApiClient _apiClient;

        public RenterBookingsController(IApiClient apiClient)
        {
            _apiClient = apiClient;
        }

        private IActionResult ValidateRenter()
        {
            var token = HttpContext.Session.GetString("JWToken");
            if (string.IsNullOrEmpty(token))
            {
                return RedirectToAction("Login", "Account");
            }

            var role = HttpContext.Session.GetInt32("UserRole");
            if (role != 2) // Renter = 2
            {
                return RedirectToAction("AccessDenied", "Account");
            }

            return null;
        }

        public async Task<IActionResult> Index()
        {
            var auth = ValidateRenter();
            if (auth != null) return auth;

            try
            {
                var token = HttpContext.Session.GetString("JWToken");
                var reservations = await _apiClient.GetMyReservationsAsync(token);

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
                        Console.WriteLine($"[RenterBookingsController] Error processing reservation {res.Id}: {ex.Message}");
                    }
                }

                // Separar reservas activas y finalizadas
                var hoy = DateTime.Today;
                var activas = bookings.Where(b => b.EndDate >= hoy && b.Status != (int)BookingStatus.Canceled).OrderByDescending(b => b.StartDate).ToList();
                var finalizadas = bookings.Where(b => b.EndDate < hoy || b.Status == (int)BookingStatus.Canceled).OrderByDescending(b => b.EndDate).ToList();

                ViewBag.Activas = activas;
                ViewBag.Finalizadas = finalizadas;

                return View(bookings);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[RenterBookingsController.Index] Exception: {ex.Message}");
                return View(new List<BookingViewModel>());
            }
        }

        [HttpPost]
        public async Task<IActionResult> Cancel(string id)
        {
            var auth = ValidateRenter();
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
                    TempData["Error"] = "No se pudo cancelar la reserva. Verifica que el estado lo permita.";
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[RenterBookingsController.Cancel] Exception: {ex.Message}");
                TempData["Error"] = "Ocurrió un error al cancelar la reserva.";
            }

            return RedirectToAction("Index");
        }
    }
}

