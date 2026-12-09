using Newtonsoft.Json.Linq;
namespace ODEliteTracker.Extensions
{
    public static class JTokenExtensions
    {
        public static long? GetLong(this JToken? tok)
            => tok?.Type is null or JTokenType.Null ? null : tok.Value<long?>();

        public static int? GetInt(this JToken? tok)
            => tok?.Type is null or JTokenType.Null ? null : tok.Value<int?>();

        public static double? GetDouble(this JToken? tok)
            => tok?.Type is null or JTokenType.Null ? null : tok.Value<double?>();

        public static bool? GetBool(this JToken? tok)
            => tok?.Type is null or JTokenType.Null ? null : tok.Value<bool?>();

        public static ulong? GetULong(this JToken? tok)
            => tok?.Type is null or JTokenType.Null ? null : tok.Value<ulong?>();
    }
}
