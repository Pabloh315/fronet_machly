namespace Machly.Web.Enums
{
    public enum MachineCategory
    {
        Servicios,
        Semillas,
        Caña
    }

    public enum UserRole
    {
        Admin,
        Provider,
        Renter
    }

    public enum BookingStatus
    {
        Pending = 0,
        Confirmed = 1,
        Canceled = 2,
        Finished = 3
    }
}
