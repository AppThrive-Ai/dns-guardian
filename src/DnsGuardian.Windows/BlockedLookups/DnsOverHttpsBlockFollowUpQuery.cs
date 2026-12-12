using System.Net;
using System.Net.Http.Headers;
using DnsGuardian.Core.BlockedLookups;
using DnsGuardian.Core.Profiles;

namespace DnsGuardian.Windows.BlockedLookups;

/// <summary>
/// Asks the follow-up question by DNS over HTTPS (RFC 8484), for Windows builds without
/// <c>DnsQueryRaw</c>. The question goes to the address of the profile <c>Use Quad9</c>
/// sets and to nowhere else; the app runs this only while that profile is in use, so it
/// is the resolver the system already sends every lookup to.
/// </summary>
/// <remarks>
/// SECURITY: the address is compiled in and never taken from a setting or an answer;
/// redirects are not followed; no cookie is kept; the answer is bounded in size and
/// treated as untrusted by its reader. The connection is checked by Windows' own
/// certificate validation, as for any https address.
/// </remarks>
public sealed class DnsOverHttpsBlockFollowUpQuery : IBlockFollowUpQuery, IDisposable
{
    private const string DnsMessageMediaType = "application/dns-message";

    private const int MaximumAnswerSizeInBytes = 4096;

    private static readonly Uri Quad9Endpoint = new(DnsProfile.Quad9Secure.DnsOverHttpsTemplate);

    private readonly HttpClient httpClient;

    /// <summary>Creates the client. Nothing is sent until a question is asked.</summary>
    public DnsOverHttpsBlockFollowUpQuery()
    {
#pragma warning disable CA2000 // The client owns and disposes the handler.
        httpClient = new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false }, disposeHandler: true)
#pragma warning restore CA2000
        {
            Timeout = TimeSpan.FromSeconds(5),

            // Quad9 answers HTTP/1.1 with "505 HTTP Version Not Supported" (seen 2026-12-11).
            DefaultRequestVersion = HttpVersion.Version20,
            DefaultVersionPolicy = HttpVersionPolicy.RequestVersionOrHigher,
            MaxResponseContentBufferSize = MaximumAnswerSizeInBytes,
        };
    }

    /// <inheritdoc />
    public async Task<byte[]?> AskAsync(byte[] query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        try
        {
            using ByteArrayContent question = new(query);
            question.Headers.ContentType = new MediaTypeHeaderValue(DnsMessageMediaType);
            using HttpRequestMessage request = new(HttpMethod.Post, Quad9Endpoint) { Content = question };
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(DnsMessageMediaType));
            using HttpResponseMessage response = await httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode || response.Content.Headers.ContentType?.MediaType != DnsMessageMediaType)
            {
                return null;
            }

            return await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException or IOException)
        {
            // No answer. The name is then treated as not blocked.
            return null;
        }
    }

    /// <inheritdoc />
    public void Dispose() => httpClient.Dispose();
}
