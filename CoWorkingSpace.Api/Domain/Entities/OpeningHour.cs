namespace CoWorkingSpace.Api.Domain.Entities
{
    public class OpeningHour : BaseEntity
    {
        public DayOfWeek Day { get; set; }
        public bool IsClosed { get; set; }
        public TimeOnly OpensAt { get; set; }
        public TimeOnly ClosesAt { get; set; }   // earlier than OpensAt = closes after midnight
    }
}
