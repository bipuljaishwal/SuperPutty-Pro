/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;

namespace SuperPutty.Utils
{
    /// <summary>
    /// Computes exponential-backoff delays with bounded jitter for session auto-reconnect.
    /// </summary>
    public sealed class ReconnectPolicy
    {
        public int BaseDelayMs { get; }
        public int MaxDelayMs { get; }
        public int MaxAttempts { get; }
        public double JitterRatio { get; }

        public ReconnectPolicy(
            int baseDelayMs = 1000,
            int maxDelayMs = 30000,
            int maxAttempts = 5,
            double jitterRatio = 0.2)
        {
            if (baseDelayMs <= 0) throw new ArgumentOutOfRangeException(nameof(baseDelayMs));
            if (maxDelayMs < baseDelayMs) throw new ArgumentOutOfRangeException(nameof(maxDelayMs));
            if (maxAttempts < 0) throw new ArgumentOutOfRangeException(nameof(maxAttempts));
            if (jitterRatio < 0.0 || jitterRatio > 0.5) throw new ArgumentOutOfRangeException(nameof(jitterRatio));

            BaseDelayMs = baseDelayMs;
            MaxDelayMs = maxDelayMs;
            MaxAttempts = maxAttempts;
            JitterRatio = jitterRatio;
        }

        public bool ShouldRetry(int attemptNumber)
        {
            return attemptNumber >= 1 && attemptNumber <= MaxAttempts;
        }

        /// <summary>
        /// Calculates the backoff delay for a 1-based attempt number.
        /// </summary>
        /// <param name="attemptNumber">1-based retry attempt index (1, 2, 3, ...).</param>
        /// <param name="jitterSample">Optional normalized sample in [0.0, 1.0] for deterministic testing.</param>
        public TimeSpan GetDelay(int attemptNumber, double? jitterSample = null)
        {
            if (attemptNumber < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(attemptNumber));
            }

            double exp = Math.Min(attemptNumber - 1, 20);
            double rawMs = Math.Min(BaseDelayMs * Math.Pow(2.0, exp), MaxDelayMs);

            if (JitterRatio > 0.0)
            {
                double sample = jitterSample.HasValue
                    ? Math.Clamp(jitterSample.Value, 0.0, 1.0)
                    : Random.Shared.NextDouble();
                double offset = (sample * 2.0 - 1.0) * JitterRatio;
                rawMs *= (1.0 + offset);
            }

            double boundedMs = Math.Clamp(rawMs, 100.0, MaxDelayMs * (1.0 + JitterRatio));
            return TimeSpan.FromMilliseconds(boundedMs);
        }
    }
}
