using AudioRoute.App.Interop;

namespace AudioRoute.App.Routing;

public sealed record PolicySetResult(bool Success, int HResult, string Message, bool Verified);

/// <summary>Thin, testable wrapper around AudioPolicyConfig (per-application render endpoint).</summary>
public sealed class PolicyAdapter : IDisposable
{
    private const string MmdevapiToken = @"\\?\SWD#MMDEVAPI#";
    private const string RenderInterfaceSuffix = "#{e6327cad-dcec-4949-ae8a-991e976a79d2}";

    private readonly object _gate = new();
    private AudioPolicyConfig? _config;
    private bool _initAttempted;

    public bool IsAvailable { get; private set; }
    public string StatusText { get; private set; } = "尚未检测";
    public int InitHResult { get; private set; }

    public bool Probe()
    {
        lock (_gate)
        {
            if (_initAttempted) return IsAvailable;
            _initAttempted = true;
            var (config, hr) = AudioPolicyConfig.TryCreate();
            InitHResult = hr;
            if (config is null)
            {
                IsAvailable = false;
                StatusText = $"接口不可用 (0x{hr:X8})";
                return false;
            }

            _config = config;
            IsAvailable = true;
            StatusText = "可用";
            return true;
        }
    }

    public string? GetAppEndpoint(uint processId, AudioRole role = AudioRole.Multimedia)
    {
        lock (_gate)
        {
            if (_config is null) return null;
            try
            {
                var (hr, id) = _config.GetPersistedDefaultEndpoint(processId, AudioFlow.Render, role);
                return hr < 0 ? null : UnpackEndpointId(id);
            }
            catch
            {
                return null;
            }
        }
    }

    /// <summary>Sets (or clears with null endpointId) the per-application render endpoint for both console and multimedia roles.</summary>
    public PolicySetResult SetAppEndpoint(uint processId, string? endpointId)
    {
        lock (_gate)
        {
            if (_config is null)
            {
                return new PolicySetResult(false, InitHResult, "按应用播放端点接口不可用", false);
            }

            var roles = new[] { AudioRole.Console, AudioRole.Multimedia };
            var packed = string.IsNullOrWhiteSpace(endpointId) ? null : PackEndpointId(endpointId);
            var firstError = 0;
            foreach (var role in roles)
            {
                int hr;
                try
                {
                    hr = _config.SetPersistedDefaultEndpoint(processId, AudioFlow.Render, role, packed);
                }
                catch (Exception ex)
                {
                    hr = ex.HResult;
                }

                if (hr < 0 && firstError == 0) firstError = hr;
            }

            // Verify by reading back both roles.
            var console = _config.GetPersistedDefaultEndpoint(processId, AudioFlow.Render, AudioRole.Console);
            var multimedia = _config.GetPersistedDefaultEndpoint(processId, AudioFlow.Render, AudioRole.Multimedia);
            var expected = Normalize(endpointId);

            var consoleOk = console.HResult >= 0 && string.Equals(Normalize(UnpackEndpointId(console.EndpointId)), expected, StringComparison.OrdinalIgnoreCase);
            var multiOk = multimedia.HResult >= 0 && string.Equals(Normalize(UnpackEndpointId(multimedia.EndpointId)), expected, StringComparison.OrdinalIgnoreCase);

            if (firstError == 0 && consoleOk && multiOk)
            {
                return new PolicySetResult(true, 0, endpointId is null ? "已清除按应用端点策略" : "已设置按应用端点策略", true);
            }

            if (firstError == 0)
            {
                firstError = unchecked((int)0x80004005);
            }

            return new PolicySetResult(false, firstError,
                $"设置未通过回读校验 (console={(consoleOk ? "ok" : Describe(console.HResult, console.EndpointId))}, multimedia={(multiOk ? "ok" : Describe(multimedia.HResult, multimedia.EndpointId))})",
                false);
        }
    }

    /// <summary>Clears every persisted per-application endpoint override (system-wide).</summary>
    public int ClearAllAppEndpoints()
    {
        lock (_gate)
        {
            if (_config is null) return InitHResult;
            try
            {
                return _config.ClearAllPersistedApplicationDefaultEndpoints();
            }
            catch (Exception ex)
            {
                return ex.HResult;
            }
        }
    }

    private static string Normalize(string? id) => string.IsNullOrWhiteSpace(id) ? string.Empty : id.Trim();

    /// <summary>Windows persists per-app endpoints as an SWD device-interface path, not a plain Core Audio id.</summary>
    internal static string PackEndpointId(string endpointId)
        => endpointId.StartsWith(MmdevapiToken, StringComparison.OrdinalIgnoreCase)
            ? endpointId
            : $"{MmdevapiToken}{endpointId.Trim()}{RenderInterfaceSuffix}";

    internal static string UnpackEndpointId(string? packed)
    {
        if (string.IsNullOrWhiteSpace(packed)) return string.Empty;
        var value = packed.Trim();
        if (value.StartsWith(MmdevapiToken, StringComparison.OrdinalIgnoreCase))
        {
            value = value[MmdevapiToken.Length..];
        }

        if (value.EndsWith(RenderInterfaceSuffix, StringComparison.OrdinalIgnoreCase))
        {
            value = value[..^RenderInterfaceSuffix.Length];
        }

        return value;
    }

    private static string Describe(int hr, string? id)
    {
        if (hr < 0) return $"0x{hr:X8}";
        return string.IsNullOrEmpty(id) ? "empty" : "mismatch";
    }

    public static string FormatHResult(int hr) => $"0x{hr:X8}";

    public void Dispose()
    {
        lock (_gate)
        {
            _config?.Dispose();
            _config = null;
            IsAvailable = false;
        }
    }
}
