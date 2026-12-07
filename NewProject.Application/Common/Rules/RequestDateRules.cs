namespace NewProject.Application.Common.Rules
{
    // Reglas de fechas de las solicitudes. Deben coincidir con utils/date-rules.js del frontend.
    public static class RequestDateRules
    {
        // Solo ajustes de checada. Nomina cierra los martes: el lunes aun se puede ajustar
        // la semana anterior; del martes en adelante solo la semana en curso.
        public static DateTime EarliestAllowedDate(DateTime today)
        {
            var offset = ((int)today.DayOfWeek + 6) % 7;
            var monday = today.Date.AddDays(-offset);
            return offset == 0 ? monday.AddDays(-7) : monday;
        }

        // Vacaciones y permisos no tienen restriccion de fecha de inicio.
        public static string? ValidateStart(DateTime date, string label, DateTime? today = null) => null;

        public static string? ValidateRange(DateTime start, DateTime end, DateTime returnDate, DateTime? today = null)
        {
            if (end.Date < start.Date)
            {
                return "La fecha final no puede ser anterior a la fecha de inicio.";
            }

            if (returnDate.Date <= end.Date)
            {
                return "La fecha de regreso debe ser posterior a la fecha final.";
            }

            return null;
        }

        public static string? ValidateAdjustmentDate(DateTime date, DateTime? today = null)
        {
            var now = (today ?? DateTime.Today).Date;
            if (date.Date > now)
            {
                return "La fecha del ajuste no puede ser futura.";
            }

            return ValidateStart(date, "La fecha del ajuste", now);
        }
    }
}
