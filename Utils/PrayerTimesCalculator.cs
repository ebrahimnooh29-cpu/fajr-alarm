using System;
using FajrIronAlarm.Models;

namespace FajrIronAlarm.Utils
{
    public static class PrayerTimesCalculator
    {
        public static DailyPrayerTimes Calculate(DateTime date, double latitude, double longitude,
            double tzOffsetHours, CalcMethod method, int asrSchool)
        {
            var today = CalculateCore(date, latitude, longitude, tzOffsetHours, method, asrSchool);
            var tomorrow = CalculateCore(date.AddDays(1), latitude, longitude, tzOffsetHours, method, asrSchool);

            TimeSpan nightDuration = tomorrow.Fajr - today.Maghrib;
            if (nightDuration.TotalHours < 0) nightDuration = nightDuration.Add(TimeSpan.FromHours(24));
            DateTime lastThird = tomorrow.Fajr - TimeSpan.FromMinutes(nightDuration.TotalMinutes / 3.0);

            var yesterday = CalculateCore(date.AddDays(-1), latitude, longitude, tzOffsetHours, method, asrSchool);
            TimeSpan curNight = today.Fajr - yesterday.Maghrib;
            DateTime lastThirdBeforeTodayFajr = today.Fajr - TimeSpan.FromMinutes(curNight.TotalMinutes / 3.0);

            today.LastThirdOfNight = DateTime.Now < today.Fajr ? lastThirdBeforeTodayFajr : lastThird;
            return today;
        }

        private static DailyPrayerTimes CalculateCore(DateTime date, double lat, double lng,
            double tz, CalcMethod method, int asrSchool)
        {
            double fajrAngle = method switch
            {
                CalcMethod.UmmAlQura => 18.5,
                CalcMethod.Egyptian => 19.5,
                CalcMethod.Karachi => 18.0,
                _ => 18.0
            };

            double ishaAngle = method switch
            {
                CalcMethod.Egyptian => 17.5,
                CalcMethod.Karachi => 18.0,
                _ => 17.0
            };

            int year = date.Year, month = date.Month, day = date.Day;
            double jd = GetJulianDate(year, month, day) - lng / (15.0 * 24.0);
            double d = jd - 2451545.0;

            double g = FixAngle(357.529 + 0.98560028 * d);
            double q = FixAngle(280.459 + 0.98564736 * d);
            double l = FixAngle(q + 1.915 * SinDeg(g) + 0.020 * SinDeg(2 * g));

            double e = 23.439 - 0.00000036 * d;
            double ra = FixHour(ArcTan2Deg(CosDeg(e) * SinDeg(l), CosDeg(l)) / 15.0);
            double decl = ArcSinDeg(SinDeg(e) * SinDeg(l));
            double eqt = q / 15.0 - ra;

            double dhuhrH = FixHour(12.0 + tz - lng / 15.0 - eqt);
            double sunriseH = dhuhrH - HourAngle(0.833, lat, decl);
            double sunsetH = dhuhrH + HourAngle(0.833, lat, decl);
            double fajrH = dhuhrH - HourAngle(fajrAngle, lat, decl);

            double shadowFactor = asrSchool == 1 ? 2.0 : 1.0;
            double asrAngle = -ArcCotDeg(shadowFactor + TanDeg(Math.Abs(lat - decl)));
            double asrH = dhuhrH + HourAngle(asrAngle, lat, decl);

            double ishaH = (method == CalcMethod.UmmAlQura)
                ? sunsetH + 1.5
                : dhuhrH + HourAngle(ishaAngle, lat, decl);

            return new DailyPrayerTimes
            {
                Fajr = HoursToDateTime(date, fajrH),
                Sunrise = HoursToDateTime(date, sunriseH),
                Dhuhr = HoursToDateTime(date, dhuhrH),
                Asr = HoursToDateTime(date, asrH),
                Maghrib = HoursToDateTime(date, sunsetH),
                Isha = HoursToDateTime(date, ishaH)
            };
        }

        public static double CalculateQiblaBearing(double latitude, double longitude)
        {
            const double kaabaLat = 21.422487;
            const double kaabaLng = 39.826206;

            double phiK = kaabaLat * Math.PI / 180.0;
            double lambdaK = kaabaLng * Math.PI / 180.0;
            double phi = latitude * Math.PI / 180.0;
            double lambda = longitude * Math.PI / 180.0;

            double dLambda = lambdaK - lambda;
            double y = Math.Sin(dLambda);
            double x = Math.Cos(phi) * Math.Tan(phiK) - Math.Sin(phi) * Math.Cos(dLambda);
            double bearing = Math.Atan2(y, x) * 180.0 / Math.PI;
            return (bearing + 360.0) % 360.0;
        }

        private static double HourAngle(double angle, double lat, double decl)
        {
            double top = -SinDeg(angle) - SinDeg(decl) * SinDeg(lat);
            double bottom = CosDeg(decl) * CosDeg(lat);
            double ratio = Math.Max(-1.0, Math.Min(1.0, top / bottom));
            return ArcCosDeg(ratio) / 15.0;
        }

        private static DateTime HoursToDateTime(DateTime date, double hours)
        {
            hours = FixHour(hours);
            int h = (int)Math.Floor(hours);
            int m = (int)Math.Round((hours - h) * 60.0);
            if (m >= 60) { m -= 60; h = (h + 1) % 24; }
            return new DateTime(date.Year, date.Month, date.Day, h, m, 0);
        }

        private static double GetJulianDate(int year, int month, int day)
        {
            if (month <= 2) { year -= 1; month += 12; }
            int a = year / 100;
            int b = 2 - a + (a / 4);
            return Math.Floor(365.25 * (year + 4716)) + Math.Floor(30.6001 * (month + 1)) + day + b - 1524.5;
        }

        private static double SinDeg(double d) => Math.Sin(d * Math.PI / 180.0);
        private static double CosDeg(double d) => Math.Cos(d * Math.PI / 180.0);
        private static double TanDeg(double d) => Math.Tan(d * Math.PI / 180.0);
        private static double ArcSinDeg(double x) => Math.Asin(x) * 180.0 / Math.PI;
        private static double ArcCosDeg(double x) => Math.Acos(x) * 180.0 / Math.PI;
        private static double ArcTan2Deg(double y, double x) => Math.Atan2(y, x) * 180.0 / Math.PI;
        private static double ArcCotDeg(double x) => Math.Atan(1.0 / x) * 180.0 / Math.PI;

        private static double FixAngle(double a)
        {
            a -= 360.0 * Math.Floor(a / 360.0);
            return a < 0 ? a + 360.0 : a;
        }

        private static double FixHour(double h)
        {
            h -= 24.0 * Math.Floor(h / 24.0);
            return h < 0 ? h + 24.0 : h;
        }
    }
}
