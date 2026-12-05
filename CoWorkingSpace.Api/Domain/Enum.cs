namespace CoWorkingSpace.Api.Domain
{
    public class Enum
    {
        public enum StaffRole { Owner = 1, Staff = 2 }
        public enum SpaceKind { SharedArea, Room, Computer, Office, Other, VirtualOffice }
        public enum VirtualServiceKind
        {
            BusinessAddress = 1,
            MailAndPackages = 2,
            PhoneNumber = 3,
            CallAnswering = 4,
            CompanyPapersAddress = 5,
            MeetingRoomHours = 6,
            Printing = 7,
            Other = 8
        }
        public enum BookingStatus { Booked, CheckedIn, Cancelled }
        public enum VisitStatus { In, Out, CancelledMistake, CancelledEarly }
        public enum PaymentMethod { Cash, Card, Transfer, PayLater }
        public enum DrawerEntryType { Expense, CashIn }
    }
}
