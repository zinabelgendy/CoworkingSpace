namespace CoWorkingSpace.Api.Domain
{
    public class Enum
    {
        public enum StaffRole { Owner = 1, Staff = 2 }
        public enum SpaceKind { SharedArea, Room, Computer, Office, Other }
        public enum BookingStatus { Booked, CheckedIn, Cancelled }
        public enum VisitStatus { In, Out, CancelledMistake, CancelledEarly }
        public enum PaymentMethod { Cash, Card, Transfer, PayLater }
        public enum DrawerEntryType { Expense, CashIn }
    }
}
