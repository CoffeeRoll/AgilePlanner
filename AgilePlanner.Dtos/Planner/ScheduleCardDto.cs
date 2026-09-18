using System;

namespace AgilePlanner.Dtos.Planner
{
    /// <summary>
    /// Timeline drag: sets ONLY the card's planned start/due dates (null clears).
    /// Every other field is preserved server-side.
    /// </summary>
    public class ScheduleCardDto
    {
        public DateTime? StartDate { get; set; }

        public DateTime? DueDate { get; set; }
    }
}
