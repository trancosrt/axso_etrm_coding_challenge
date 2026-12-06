namespace Axpo.PowerIntraDayReport.Core.Helpers
{
    public static class TimeHelper
    {
        private static readonly TimeZoneInfo LondonTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/London");

        public static DateTime GetCurrentLondonTime(TimeProvider timeProvider) => 
            TimeZoneInfo.ConvertTimeFromUtc(timeProvider.GetUtcNow().UtcDateTime, LondonTimeZone); 
         
    }
}
