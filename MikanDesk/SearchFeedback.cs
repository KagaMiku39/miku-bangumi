using System.Net.Http;
using System.Xml;

partial class Desk {
    internal static string PartialHint(string error){
        var sources=new[]{"NYAA","动漫花园","AnimeGarden","蜜柑计划"}.Where(name=>error.Contains(name+" 暂时不可用")).ToArray();
        if(sources.Length>0)return sources[0]+(sources.Length>1?" 等来源":"")+"暂不可用，已保留可选集";
        return error.Contains("超时")?"部分来源超时，已保留可选集":"部分来源暂不可用，已保留可选集";
    }
    internal static (string Title,string Advice) SearchIssue(Exception ex)=>ex switch{
        OperationCanceledException or TimeoutException=>("搜索超时","站点响应较慢，请稍后重试。"),
        XmlException or InvalidDataException=>("无法解析搜索结果","站点返回的内容无法识别，请稍后重试。"),
        HttpRequestException {StatusCode:System.Net.HttpStatusCode.TooManyRequests}=>("站点限制了请求频率","请稍后再试，避免连续提交。"),
        HttpRequestException {StatusCode:not null}=>("搜索站点暂不可用","请稍后重试，或打开本地种子。"),
        _=>("无法连接搜索站点","请检查网络连接后重试。")
    };
}
