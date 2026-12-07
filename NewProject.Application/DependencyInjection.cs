using Microsoft.Extensions.DependencyInjection;
using MultipleFormat.Application.Modules.ChangesDepOrShifRequest;
using MultipleFormat.Application.Modules.EmployeeInfo;
using MultipleFormat.Application.Modules.Employees;
using MultipleFormat.Application.Modules.PermissionsRequest;
using MultipleFormat.Application.Modules.TimesAdjustmentRequest;
using MultipleFormat.Application.Modules.VacationsRequest;
using NewProject.Application.Common.CurrentUser;
using NewProject.Application.Modules.Dashboard;
using MultipleFormat.Application.Modules.FormRequests;
using MultipleFormat.Application.Modules.Supervisors;
using NewProject.Application.Modules.Users;
using System;
using System.Collections.Generic;
using System.Text;

namespace NewProject.Application
{
    public static class DependencyInjection
    {
        public static IServiceCollection AddApplication(

       this IServiceCollection services)
        {
            services.AddSingleton(sp => new NewProject.Application.Common.Storage.AttachmentStorage(
                sp.GetService<Microsoft.Extensions.Configuration.IConfiguration>()?["Attachments:RootPath"]));
            services.AddScoped<DashboardService>();
            services.AddScoped<VacationRequestService>(); 
            services.AddScoped<PermissionRequestService>();
            services.AddScoped<ChangesDepOrShiftRequestService>();
            services.AddScoped<TimeAdjustmentRequestService>();           
            services.AddScoped<EmployeeInfoService>();
            services.AddScoped<FormRequestService>();
            services.AddScoped<FormRequestApprovalService>();
            services.AddScoped<FormRequestAdminService>();
            services.AddSingleton<Microsoft.Extensions.Options.IOptions<NewProject.Application.Common.Email.EmailOptions>>(sp =>
            {
                var s = sp.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>().GetSection("Email");
                var o = new NewProject.Application.Common.Email.EmailOptions
                {
                    Enabled = bool.TryParse(s["Enabled"], out var en) && en,
                    Host = s["Host"] ?? string.Empty,
                    Port = int.TryParse(s["Port"], out var port) ? port : 25,
                    EnableSsl = bool.TryParse(s["EnableSsl"], out var ssl) && ssl,
                    UserName = s["UserName"],
                    Password = s["Password"],
                    From = s["From"] ?? string.Empty,
                    FromDisplayName = s["FromDisplayName"] ?? "MultiFormat",
                    TestRecipient = s["TestRecipient"],
                    AppUrl = s["AppUrl"] ?? "https://juainet1/DotNet/"
                };
                return Microsoft.Extensions.Options.Options.Create(o);
            });
            services.AddScoped<NewProject.Application.Common.Email.RequestNotifier>();
            services.AddScoped<NewProject.Application.Common.Email.IEmailService, NewProject.Application.Common.Email.SmtpEmailService>();
            services.AddScoped<SupervisorService>();
            services.AddScoped<UserService>();
            services.AddScoped<EmployeeSupervisorService>();
            services.AddScoped<ICurrentUserService, CurrentUserService>();

            return services;
        }
    }
}
