using System.Net;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MultipleFormat.Domain.Common.Enums;
using NewProject.Infrastructure.Persistence;

namespace NewProject.Application.Common.Email
{
    // Arma y envia los correos del flujo de solicitudes. Nunca lanza excepciones:
    // un fallo de correo no debe afectar la operacion que lo origina.
    public class RequestNotifier
    {
        private const string Navy = "#162852";
        private const string Orange = "#fb8421";

        private readonly MultipleFormatDbContext _ctx;
        private readonly IEmailService _email;
        private readonly EmailOptions _options;
        private readonly ILogger<RequestNotifier> _logger;

        public RequestNotifier(
            MultipleFormatDbContext ctx,
            IEmailService email,
            IOptions<EmailOptions> options,
            ILogger<RequestNotifier> logger)
        {
            _ctx = ctx;
            _email = email;
            _options = options.Value;
            _logger = logger;
        }

        // Solicitud nueva -> supervisor.
        public Task NotifyCreatedAsync(int formRequestId, CancellationToken ct = default) =>
            SafeAsync(formRequestId, async info =>
            {
                var to = Recipients(info.SupervisorEmail);
                return Build(to, info, $"Nueva solicitud #{info.Id} pendiente de tu revisión",
                    "Nueva solicitud por revisar",
                    $"{Enc(info.EmployeeName)} envió una solicitud que requiere tu decisión.",
                    "Pendiente de aprobación", "#d48806", "Revisar solicitud");
            }, ct);

        // Aprobada o rechazada por el supervisor -> empleado; si se aprueba, tambien a los admin.
        public async Task NotifyDecisionAsync(int formRequestId, RequestStatus status, CancellationToken ct = default)
        {
            var approved = status == RequestStatus.Approved;
            await SafeAsync(formRequestId, info => Task.FromResult(Build(
                Recipients(info.EmployeeEmail),
                info,
                approved ? $"Solicitud #{info.Id} aprobada" : $"Solicitud #{info.Id} rechazada",
                approved ? "Tu solicitud fue aprobada" : "Tu solicitud fue rechazada",
                approved
                    ? "Tu supervisor aprobó la solicitud. Recursos Humanos la procesará en breve."
                    : "Tu supervisor rechazó la solicitud. Revisa los comentarios para más detalle.",
                approved ? "Aprobada" : "Rechazada",
                approved ? "#389e0d" : "#cf1322",
                "Ver solicitud")), ct);

            if (approved)
            {
                await SafeAsync(formRequestId, async info =>
                {
                    var admins = await AdminEmailsAsync(ct);
                    return Build(admins, info, $"Solicitud #{info.Id} lista para completar",
                        "Solicitud lista para completar",
                        $"La solicitud de {Enc(info.EmployeeName)} fue aprobada por su supervisor y está lista para que Recursos Humanos la complete.",
                        "Aprobada por supervisor", "#389e0d", "Completar solicitud");
                }, ct);
            }
        }

        // Cancelada por el empleado -> empleado y supervisor.
        public Task NotifyCancelledAsync(int formRequestId, CancellationToken ct = default) =>
            SafeAsync(formRequestId, info => Task.FromResult(Build(
                Recipients(info.EmployeeEmail, info.SupervisorEmail),
                info, $"Solicitud #{info.Id} cancelada",
                "Solicitud cancelada",
                $"{Enc(info.EmployeeName)} canceló la solicitud. Ya no requiere ninguna acción.",
                "Cancelada", "#8c8c8c", "Ver solicitud")), ct);

        // Completada por RH -> empleado y supervisor.
        public Task NotifyCompletedAsync(int formRequestId, CancellationToken ct = default) =>
            SafeAsync(formRequestId, info => Task.FromResult(Build(
                Recipients(info.EmployeeEmail, info.SupervisorEmail),
                info, $"Solicitud #{info.Id} completada",
                "Solicitud completada",
                "Recursos Humanos completó la solicitud.",
                "Completada", "#08979c", "Ver solicitud")), ct);

        private async Task SafeAsync(int formRequestId, Func<RequestInfo, Task<EmailMessage?>> factory, CancellationToken ct)
        {
            try
            {
                var info = await LoadAsync(formRequestId, ct);
                if (info == null) return;

                var message = await factory(info);
                if (message == null || message.To.Count == 0) return;

                await _email.SendAsync(message, ct);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "No se pudo preparar el correo de la solicitud {Id}", formRequestId);
            }
        }

        private async Task<RequestInfo?> LoadAsync(int formRequestId, CancellationToken ct)
        {
            var info = await (from fr in _ctx.FormRequests.AsNoTracking()
                          join e in _ctx.Employees.AsNoTracking() on fr.EmployeeId equals e.Id
                          where fr.Id == formRequestId
                          select new RequestInfo
                          {
                              Id = fr.Id,
                              FormType = fr.FormType,
                              Created = fr.CreatedDate,
                              Comments = fr.Comments,
                              EmployeeName = e.FullName,
                              EmployeeEmail = e.Email,
                              SupervisorEmail = e.Supervisor != null ? e.Supervisor.Email : null
                          }).FirstOrDefaultAsync(ct);
            if (info != null) await LoadDetailsAsync(info, ct);
            return info;
        }

        private async Task LoadDetailsAsync(RequestInfo info, CancellationToken ct)
        {
            static string D(DateTime x) => x.ToString("dd/MM/yyyy");
            var d = info.Details;
            switch (info.FormType)
            {
                case FormType.Vacation:
                    var v = await _ctx.VacationRequests.AsNoTracking().FirstOrDefaultAsync(x => x.FormRequestId == info.Id, ct);
                    if (v == null) break;
                    d.Add(("Periodo", $"{D(v.StartDate)} al {D(v.EndDate)}"));
                    d.Add(("Regreso", D(v.ReturnDate)));
                    d.Add(("Días", v.VacationDays.ToString()));
                    break;
                case FormType.Permission:
                    var p = await _ctx.PermissionRequests.AsNoTracking().FirstOrDefaultAsync(x => x.FormRequestId == info.Id, ct);
                    if (p == null) break;
                    d.Add(("Tipo de permiso", p.PermissionType.ToString()));
                    d.Add(("Periodo", p.StartDate.Date == p.EndDate.Date ? D(p.StartDate) : $"{D(p.StartDate)} al {D(p.EndDate)}"));
                    d.Add(("Regreso", D(p.ReturnDate)));
                    d.Add(("Días", p.PermissionDays.ToString()));
                    if (!string.IsNullOrWhiteSpace(p.SwapDetail)) d.Add(("Detalle del cambio", p.SwapDetail!));
                    break;
                case FormType.TimeAdjustment:
                    var t = await _ctx.TimeAdjustmentRequests.AsNoTracking().FirstOrDefaultAsync(x => x.FormRequestId == info.Id, ct);
                    if (t == null) break;
                    d.Add(("Fecha del ajuste", D(t.AdjustmentDate)));
                    d.Add(("Checada faltante", t.MissingPunchType.ToString()));
                    if (t.EntryTime.HasValue) d.Add(("Entrada", t.EntryTime.Value.ToString(@"hh\:mm")));
                    if (t.ExitTime.HasValue) d.Add(("Salida", t.ExitTime.Value.ToString(@"hh\:mm")));
                    d.Add(("Justificación", t.Justification));
                    break;
            }
        }

        private async Task<List<string>> AdminEmailsAsync(CancellationToken ct)
        {
            var emails = await (from account in _ctx.IDMAccounts.AsNoTracking()
                                join accountRole in _ctx.IDMAccountRoles.AsNoTracking() on account.Id equals accountRole.AccountId
                                join role in _ctx.IDMRoles.AsNoTracking() on accountRole.RoleId equals role.Id
                                where account.IsActive && role.IsActive && role.RoleName == nameof(Roles.Admin)
                                select account.Email).ToListAsync(ct);
            return Recipients(emails.ToArray());
        }

        private static List<string> Recipients(params string?[] emails) =>
            emails.Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x => x!.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

        private static string TypeName(FormType type) => type switch
        {
            FormType.Vacation => "Vacaciones",
            FormType.Permission => "Permiso",
            FormType.TimeAdjustment => "Ajuste de checada",
            FormType.DepartmentShiftChange => "Cambio de departamento o turno",
            _ => type.ToString()
        };

        private static string Enc(string? value) => WebUtility.HtmlEncode(value ?? string.Empty);

        private EmailMessage Build(List<string> to, RequestInfo info, string subject, string title,
            string intro, string statusText, string statusColor, string buttonText)
        {
            var rows = new StringBuilder();
            void Row(string label, string value) => rows.Append(
                $"<tr><td style=\"padding:8px 0;color:#8c8c8c;font-size:13px;width:130px;vertical-align:top\">{label}</td>" +
                $"<td style=\"padding:8px 0;color:{Navy};font-size:14px;font-weight:600\">{value}</td></tr>");

            Row("Folio", $"#{info.Id}");
            Row("Tipo", Enc(TypeName(info.FormType)));
            Row("Empleado", Enc(info.EmployeeName));
            foreach (var (label, value) in info.Details) Row(label, Enc(value));
            Row("Fecha de solicitud", info.Created.ToLocalTime().ToString("dd/MM/yyyy"));
            if (!string.IsNullOrWhiteSpace(info.Comments))
            {
                Row("Comentarios", Enc(info.Comments).Replace("\n", "<br>"));
            }

            var html =
$@"<!DOCTYPE html><html><body style=""margin:0;padding:0;background:#f5f5f5"">
<table role=""presentation"" width=""100%"" cellpadding=""0"" cellspacing=""0"" style=""background:#f5f5f5;padding:24px 0;font-family:Segoe UI,Arial,sans-serif"">
<tr><td align=""center"">
<table role=""presentation"" width=""560"" cellpadding=""0"" cellspacing=""0"" style=""max-width:560px;width:100%;background:#ffffff;border-radius:8px;overflow:hidden;border:1px solid #e8e8e8"">
<tr><td style=""background:{Navy};padding:20px 28px;border-bottom:4px solid {Orange}"">
<span style=""color:#ffffff;font-size:20px;font-weight:700;letter-spacing:.5px"">MultiFormat</span></td></tr>
<tr><td style=""padding:28px"">
<h1 style=""margin:0 0 8px;font-size:20px;color:{Navy}"">{Enc(title)}</h1>
<p style=""margin:0 0 16px;font-size:14px;color:#595959;line-height:1.5"">{intro}</p>
<span style=""display:inline-block;background:{statusColor};color:#ffffff;font-size:12px;font-weight:600;padding:4px 12px;border-radius:12px"">{Enc(statusText)}</span>
<table role=""presentation"" width=""100%"" cellpadding=""0"" cellspacing=""0"" style=""margin-top:16px;border-top:1px solid #f0f0f0"">{rows}</table>
<div style=""margin-top:24px""><a href=""{Enc(_options.AppUrl.TrimEnd('/') + "/multiFormat/" + info.Id)}"" style=""display:inline-block;background:{Orange};color:#ffffff;text-decoration:none;font-weight:600;font-size:14px;padding:10px 24px;border-radius:6px"">{Enc(buttonText)}</a></div>
</td></tr>
<tr><td style=""background:#fafafa;padding:14px 28px;font-size:12px;color:#8c8c8c;border-top:1px solid #f0f0f0"">Este es un mensaje automático, por favor no respondas a este correo.</td></tr>
</table></td></tr></table></body></html>";

            return new EmailMessage { To = to, Subject = subject, Body = html, IsHtml = true };
        }

        private class RequestInfo
        {
            public int Id { get; set; }
            public FormType FormType { get; set; }
            public DateTime Created { get; set; }
            public string? Comments { get; set; }
            public string EmployeeName { get; set; } = string.Empty;
            public string? EmployeeEmail { get; set; }
            public string? SupervisorEmail { get; set; }
            public List<(string Label, string Value)> Details { get; } = new();
        }
    }
}
