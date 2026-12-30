namespace AEAssist4.DutyFlow.Repository;

/// <summary>第三方亲信/副本流程配置仓库源的认证状态。</summary>
public enum DutyFlowSourceAuthState : byte
{
    /// <summary>公开仓库源或尚未检测到认证要求。</summary>
    None,

    /// <summary>远端返回未授权且提供了浏览器回环认证入口，等待用户授权。</summary>
    Required,

    /// <summary>已启动本地回环回调并打开浏览器，等待用户完成授权。</summary>
    Authorizing,

    /// <summary>已持有有效访问凭据。</summary>
    Authorized,

    /// <summary>授权流程失败、超时或被远端拒绝，可重新发起授权。</summary>
    Failed,
}

/// <summary>远端仓库源通过 401 响应声明的标准浏览器回环 OAuth 认证端点描述。</summary>
public sealed record DutyFlowRepositoryAuthDescriptor(
    string Type,
    string Provider,
    Uri AuthorizeUri,
    Uri TokenUri,
    Uri? RefreshUri);

/// <summary>单个仓库源持久化到本地 <c>DutyFlowRepos/.auth.json</c> 的访问凭据。</summary>
internal sealed record DutyFlowSourceAuthCredential(
    string AccessToken,
    string? RefreshToken,
    DateTimeOffset? ExpiresAtUtc,
    string? AccountLabel,
    string? Provider,
    string? AuthorizeUrl,
    string? TokenUrl,
    string? RefreshUrl);

/// <summary>单个仓库源暴露给 UI 的只读认证状态快照。</summary>
public sealed record DutyFlowSourceAuthSnapshot(
    DutyFlowSourceAuthState State,
    string? Provider,
    string? AccountLabel,
    DutyFlowRepositoryAuthDescriptor? Descriptor,
    string? Error)
{
    /// <summary>无认证需求的空状态快照。</summary>
    public static readonly DutyFlowSourceAuthSnapshot None = new(
        DutyFlowSourceAuthState.None,
        Provider: null,
        AccountLabel: null,
        Descriptor: null,
        Error: null);
}
