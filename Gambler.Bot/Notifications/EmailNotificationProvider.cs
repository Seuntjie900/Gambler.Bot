using Gambler.Bot.Interfaces;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Gambler.Bot.Notifications
{
    /// <summary>Sends notifications through the email provider in the settings.</summary>
    public sealed class EmailNotificationProvider : INotificationProvider
    {
        readonly IEmailProvider email;

        public EmailNotificationProvider(IEmailProvider email) => this.email = email ?? throw new ArgumentNullException(nameof(email));

        public string Name => "Email";

        public Task SendAsync(string title, string message, CancellationToken cancellationToken) => email.Send(title, message, cancellationToken);
    }
}
