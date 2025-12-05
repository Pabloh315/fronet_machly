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
    public class ProviderBookingsController : Controller
    {
        private readonly IApiClient _apiClient;

        public ProviderBookingsController(IApiClient apiClient)
        {
            _apiClient = apiClient;
        }

        private IActionResult ValidateProvider()
        {
            var token = HttpContext.Session.GetString("JWToken");
            if (string.IsNullOrEmpty(token))
            {
                return RedirectToAction("Login", "Account");
            }

            var role = HttpContext.Session.GetInt32("UserRole");
            if (role != 1) // Provider = 1
            {
                return RedirectToAction("AccessDenied", "Account");
            }

            return null;
        }

        public async Task<IActionResult> Index()
        {
            var auth = ValidateProvider();
            if (auth != null) return auth;

            try
            {
                var token = HttpContext.Session.GetString("JWToken");
                var reservations = await _apiClient.GetProviderReservationsAsync(token);

                // Convertir ReservationDto a BookingViewModel para la vista
                var bookings = new List<BookingViewModel>();
                foreach (var res in reservations ?? new List<ReservationDto>())
                {
                    try
                    {
                        // Obtener información de la máquina
                        var machine = await _apiClient.GetAsync<MachineViewModel>($"/api/machines/{res.MachineId}");
                        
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
                            ProviderName = HttpContext.Session.GetString("UserName") ?? "Proveedor",
                            StartDate = res.StartDate,
                            EndDate = res.EndDate,
                            Status = res.Status,
                            TotalPrice = res.TotalPrice,
                            CreatedAt = res.CreatedAt
                        });
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"[ProviderBookingsController] Error processing reservation {res.Id}: {ex.Message}");
                    }
                }

                // Separar por estado
                var hoy = DateTime.Today;
                var pendientes = bookings.Where(b => b.Status == (int)BookingStatus.Pending).OrderBy(b => b.StartDate).ToList();
                var confirmadas = bookings.Where(b => b.Status == (int)BookingStatus.Confirmed).OrderBy(b => b.StartDate).ToList();
                var finalizadas = bookings.Where(b => b.Status == (int)BookingStatus.Finished || (b.EndDate < hoy && b.Status != (int)BookingStatus.Canceled)).OrderByDescending(b => b.EndDate).ToList();
                var canceladas = bookings.Where(b => b.Status == (int)BookingStatus.Canceled).OrderByDescending(b => b.CreatedAt).ToList();

                ViewBag.Pendientes = pendientes;
                ViewBag.Confirmadas = confirmadas;
                ViewBag.Finalizadas = finalizadas;
                ViewBag.Canceladas = canceladas;

                return View(bookings);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[ProviderBookingsController.Index] Exception: {ex.Message}");
                return View(new List<BookingViewModel>());
            }
        }

        [HttpPost]
        public async Task<IActionResult> Confirm(string id)
        {
            var auth = ValidateProvider();
            if (auth != null) return auth;

            try
            {
                var token = HttpContext.Session.GetString("JWToken");
                var success = await _apiClient.UpdateReservationStatusAsync(id, (int)BookingStatus.Confirmed, token);

                if (success)
                {
                    TempData["Success"] = "Reserva confirmada exitosamente.";
                }
                else
                {
                    TempData["Error"] = "No se pudo confirmar la reserva.";
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[ProviderBookingsController.Confirm] Exception: {ex.Message}");
                TempData["Error"] = "Ocurrió un error al confirmar la reserva.";
            }

            return RedirectToAction("Index");
        }

        [HttpPost]
        public async Task<IActionResult> Cancel(string id)
        {
            var auth = ValidateProvider();
            if (auth != null) return auth;

            try
            {
                var token = HttpContext.Session.GetString("JWToken");
                var success = await _apiClient.UpdateReservationStatusAsync(id, (int)BookingStatus.Canceled, token);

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
                Console.WriteLine($"[ProviderBookingsController.Cancel] Exception: {ex.Message}");
                TempData["Error"] = "Ocurrió un error al cancelar la reserva.";
            }

            return RedirectToAction("Index");
        }

        [HttpPost]
        public async Task<IActionResult> Finish(string id)
        {
            var auth = ValidateProvider();
            if (auth != null) return auth;

            try
            {
                var token = HttpContext.Session.GetString("JWToken");
                var success = await _apiClient.UpdateReservationStatusAsync(id, (int)BookingStatus.Finished, token);

                if (success)
                {
                    TempData["Success"] = "Reserva marcada como finalizada.";
                }
                else
                {
                    TempData["Error"] = "No se pudo finalizar la reserva.";
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[ProviderBookingsController.Finish] Exception: {ex.Message}");
                TempData["Error"] = "Ocurrió un error al finalizar la reserva.";
            }

            return RedirectToAction("Index");
        }
    }
}
