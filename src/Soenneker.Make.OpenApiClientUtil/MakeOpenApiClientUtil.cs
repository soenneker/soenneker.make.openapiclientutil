using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Kiota.Abstractions.Authentication;
using Microsoft.Kiota.Http.HttpClientLibrary;
using Soenneker.Dictionaries.SingletonKeys;
using Soenneker.Extensions.Configuration;
using Soenneker.Extensions.ValueTask;
using Soenneker.Make.HttpClients.Abstract;
using Soenneker.Make.OpenApiClientUtil.Abstract;
using Soenneker.Make.OpenApiClient;

namespace Soenneker.Make.OpenApiClientUtil;

/// <inheritdoc cref="IMakeOpenApiClientUtil" />
public sealed class MakeOpenApiClientUtil : IMakeOpenApiClientUtil
{
    private volatile Tuple<string, string>? _lastBaseUrl;
    private readonly SingletonKeyDictionary<(string ApiKey, string BaseUrl), MakeOpenApiClient> _clients;
    private readonly IMakeOpenApiHttpClient _httpClientUtil;
    private readonly IConfiguration _configuration;
    private readonly string _baseUrl;

    public MakeOpenApiClientUtil(IMakeOpenApiHttpClient httpClientUtil, IConfiguration configuration)
    {
        _httpClientUtil = httpClientUtil;
        _configuration = configuration;
        _baseUrl = configuration["Make:ClientBaseUrl"] ?? "https://us1.make.com/api/v2";
        _clients = new SingletonKeyDictionary<(string ApiKey, string BaseUrl), MakeOpenApiClient>(CreateClient);
    }

    private async ValueTask<MakeOpenApiClient> CreateClient((string ApiKey, string BaseUrl) connectionKey, CancellationToken token)
    {
        (string apiKey, string baseUrl) = connectionKey;
        HttpClient httpClient = await _httpClientUtil.Get(apiKey, baseUrl, token).NoSync();
        var requestAdapter = new HttpClientRequestAdapter(
            new AnonymousAuthenticationProvider(), httpClient: httpClient)
        {
            BaseUrl = baseUrl
        };

        return new MakeOpenApiClient(requestAdapter);
    }

    public ValueTask<MakeOpenApiClient> Get(CancellationToken cancellationToken = default)
    {
        return Get(_configuration.GetStringStrict("Make:ApiKey"), _baseUrl, cancellationToken);
    }

    public ValueTask<MakeOpenApiClient> Get(string apiKey, CancellationToken cancellationToken = default)
    {
        return Get(apiKey, _baseUrl, cancellationToken);
    }

    public ValueTask<MakeOpenApiClient> Get(string apiKey, string baseUrl, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(apiKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(baseUrl);

        if (apiKey.Contains('\0'))
            throw new ArgumentException("A credential cannot contain a null character.", nameof(apiKey));

        // Cache only URI normalization. Different credentials for the same endpoint share this work.
        Tuple<string, string>? url = _lastBaseUrl;
        if (url == null || url.Item1 != baseUrl)
        {
            string normalized = new Uri(baseUrl, UriKind.Absolute).AbsoluteUri.TrimEnd('/');
            _lastBaseUrl = url = Tuple.Create(baseUrl, normalized);
        }

        return _clients.Get((apiKey, url.Item2), cancellationToken);
    }

    public void Dispose()
    {
        _lastBaseUrl = null;
        _clients.Dispose();
    }

    public ValueTask DisposeAsync()
    {
        _lastBaseUrl = null;
        return _clients.DisposeAsync();
    }
}
