using System;
using System.Globalization;

namespace FajrIronAlarm.Utils
{
    public static class HijriDateHelper
    {
        private static readonly string[] HijriMonths =
        {
            "محرم", "صفر", "ربيع الأول", "ربيع الآخر",
            "جمادى الأولى", "جمادى الآخرة", "رجب", "شعبان",
            "رمضان", "شوال", "ذو القعدة", "ذو الحجة"
        };

        private static readonly string[] ArabicDays =
        {
            "الأحد", "الإثنين", "الثلاثاء", "الأربعاء", "الخميس", "الجمعة", "السبت"
        };

        public static string GetFormattedHijriDate(DateTime gregorianDate, int dayOffset = 0)
        {
            DateTime adjusted = gregorianDate.AddDays(dayOffset);
            string dayName = ArabicDays[(int)gregorianDate.DayOfWeek];

            try
            {
                var cal = new UmAlQuraCalendar();
                int hYear = cal.GetYear(adjusted);
                int hMonth = cal.GetMonth(adjusted);
                int hDay = cal.GetDayOfMonth(adjusted);
                string monthName = HijriMonths[Math.Clamp(hMonth - 1, 0, 11)];
                return $"{dayName} {hDay} {monthName} {hYear} هـ";
            }
            catch
            {
                var (y, m, d) = KuwaitiHijri(adjusted);
                string monthName = HijriMonths[Math.Clamp(m - 1, 0, 11)];
                return $"{dayName} {d} {monthName} {y} هـ";
            }
        }

        private static (int year, int month, int day) KuwaitiHijri(DateTime dt)
        {
            int d = dt.Day, m = dt.Month, y = dt.Year;
            if (m < 3) { y -= 1; m += 12; }
            int a = y / 100;
            int b = 2 - a + (a / 4);
            double jd = Math.Floor(365.25 * (y + 4716)) + Math.Floor(30.6001 * (m + 1)) + d + b - 1524.5;
            double z = jd - 1948439.5;
            int cycles = (int)Math.Floor(z / 10631.0);
            double rem = z - cycles * 10631.0;
            int j = (int)Math.Floor((rem - 0.1335) / 354.36667);
            int hYear = 30 * cycles + j + 1;
            rem -= Math.Floor(j * 354.36667 + 0.1335);
            int hMonth = Math.Min(12, (int)Math.Ceiling((rem + 28.5001) / 29.5));
            int hDay = Math.Max(1, (int)Math.Floor(rem - Math.Floor(29.5001 * hMonth - 29)) + 1);
            return (hYear, hMonth, hDay);
        }
    }
}
