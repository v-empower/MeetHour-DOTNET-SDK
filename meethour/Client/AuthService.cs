using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace MeetHour
{
    public sealed partial class AuthService
    {
        /// <summary>
        /// Logs in with the password grant, using the client id and secret from the client options.
        /// The returned access and refresh tokens are stored on the client.
        /// </summary>
        public Task<JsonElement> LoginAsync(string username, string password, CancellationToken cancellationToken = default)
            => LoginAsync(new Dictionary<string, object?> { ["username"] = username, ["password"] = password }, cancellationToken);
    }

    public sealed partial class MeetHourClient
    {
        /// <summary>
        /// Logs in with the password grant, using the client id and secret from the client options.
        /// The returned access and refresh tokens are stored on the client.
        /// </summary>
        public Task<JsonElement> LoginAsync(string username, string password, CancellationToken cancellationToken = default)
            => Auth.LoginAsync(username, password, cancellationToken);
    }
}
