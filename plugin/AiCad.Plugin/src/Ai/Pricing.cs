using System;
using System.Globalization;

namespace AiCad.Ai
{
    /// <summary>
    /// 예상 비용 (원). Claude 공식 가격표(100만 토큰당 USD) 기준, 1달러 = 1,400원으로 대략 환산.
    /// 실제 청구액은 각 AI 회사 콘솔의 사용 내역이 기준이다.
    /// </summary>
    public static class Pricing
    {
        public const double KrwPerUsd = 1400;

        private sealed class Rate { public double In, Out, CacheReadMul; }

        private static Rate Claude(string model)
        {
            string m = (model ?? "").ToLowerInvariant();
            if (m.Contains("haiku")) return new Rate { In = 0.10, Out = 0.50, CacheReadMul = 0.1 };
            if (m.Contains("opus")) return new Rate { In = 4, Out = 20, CacheReadMul = 0.05 };
            if (m.Contains("fable") || m.Contains("mythos")) return new Rate { In = 8, Out = 40, CacheReadMul = 0.025 };
            if (m.Contains("sonnet")) return new Rate { In = 2, Out = 10, CacheReadMul = 0.05 };
            return null;
        }

        /// <summary>예상 비용(원). 가격을 모르는 모델이면 null.</summary>
        public static double? Krw(IAiProvider provider, Usage u)
        {
            if (provider == null || u == null) return null;
            Rate r = provider is ClaudeProvider ? Claude(provider.Model) : null;
            if (r == null) return null;
            int w1h = Math.Min(u.CacheWrite1h, u.CacheWrite), w5m = u.CacheWrite - w1h;
            double usd = (u.Input * r.In + w5m * r.In * 1.25 + w1h * r.In * 2.0 + u.CacheRead * r.In * r.CacheReadMul + u.Output * r.Out) / 1e6;
            return usd * KrwPerUsd;
        }

        public static string Text(double? krw)
        {
            if (krw == null) return null;
            double v = krw.Value;
            if (v < 1) return "1원 미만";
            return "약 " + Math.Round(v).ToString("#,##0", CultureInfo.InvariantCulture) + "원";
        }

        public static string Tokens(Usage u)
        {
            int total = u.Input + u.CacheRead + u.CacheWrite;
            return $"입력 {total:#,##0}(캐시 {u.CacheRead:#,##0}) · 출력 {u.Output:#,##0} 토큰";
        }
    }
}
