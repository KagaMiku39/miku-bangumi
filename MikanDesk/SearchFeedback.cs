using System.Net.Http;
using System.Xml;

partial class Desk {
    static bool IsSearchFailure(Exception ex)=>ex is HttpRequestException or IOException or InvalidDataException or
        XmlException or System.Text.Json.JsonException or OperationCanceledException or TimeoutException or ArgumentException or InvalidOperationException;
    internal static string PartialHint(string error,int retained,bool selected=false){
        var sources=new[]{"NYAA","动漫花园","AnimeGarden","蜜柑计划"}.Where(name=>error.Contains(name+" 暂时不可用")).ToArray();
        string reason=sources.Length>0?sources[0]+(sources.Length>1?$" 等 {sources.Length} 个来源":"")+"暂不可用":
            error.Contains("超时")?"部分来源超时":"部分来源暂不可用";
        if(error is "无法解析搜索结果" or "无法连接搜索站点" or "站点限制了请求频率" or "搜索站点暂不可用")reason=error;
        return reason+(selected?"，取消勾选后可重试":$"，已保留 {retained} 集");
    }
    internal static (string Title,string Advice) SearchIssue(Exception ex)=>ex switch{
        OperationCanceledException or TimeoutException=>("搜索超时","站点响应较慢，请稍后重试。"),
        XmlException or System.Text.Json.JsonException or InvalidDataException=>("无法解析搜索结果","站点返回的内容无法识别，请稍后重试。"),
        HttpRequestException {StatusCode:System.Net.HttpStatusCode.TooManyRequests}=>("站点限制了请求频率","请稍后再试，避免连续提交。"),
        HttpRequestException {StatusCode:not null}=>("搜索站点暂不可用","请稍后重试，或打开本地种子。"),
        _=>("无法连接搜索站点","请检查网络连接后重试。")
    };
}
