using System.Diagnostics;
using Hampcoders.Electrolink.API.Planning.Application.Internal.OutboundServices;
using Hampcoders.Electrolink.API.Planning.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.Planning.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Planning.Domain.Services;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;

namespace Hampcoders.Electrolink.API.Planning.Application.Internal.CommandServices;

/// <summary>Ranks technician candidates with fixed weights; fully deterministic, no external calls.</summary>
public class DeterministicMatchingService : IMatchingService
{
    private readonly ILogger<DeterministicMatchingService> _logger;

    private const double DistanceWeight = 0.30;
    private const double RatingWeight = 0.25;
    private const double ExperienceWeight = 0.20;
    private const double ResponseTimeWeight = 0.15;
    private const double IoTBonusWeight = 0.10;
    private const double MaxDistanceKm = 100.0;
    private const int MaxResponseTimeMinutes = 120;
    private const int MaxCandidates = 20;

    public DeterministicMatchingService(ILogger<DeterministicMatchingService> logger)
    {
        _logger = logger;
    }

    public Task<MatchingResult> FindBestCandidateAsync(
        RequestId requestId,
        IReadOnlyList<EnrichedCandidate> candidates,
        ServiceRequest request,
        CancellationToken ct = default)
    {
        var stopwatch = Stopwatch.StartNew();

        var filtered = HardFilterCandidates(candidates.ToList(), request);

        if (!filtered.Any())
        {
            _logger.LogWarning("No candidates passed hard filtering for RequestId {RequestId}", requestId.Value);
            throw new InvalidOperationException("No candidates available after filtering.");
        }

        var cappedCandidates = filtered
            .OrderByDescending(c => c.Rating)
            .Take(MaxCandidates)
            .ToList();

        var scored = ScoreDeterministically(cappedCandidates, request);
        stopwatch.Stop();

        var top = scored.OrderByDescending(s => s.Score).First();
        var best = cappedCandidates.First(c => c.TechnicianId == top.TechnicianId);
        var score = MatchingScore.AIFallback(top.Score);

        _logger.LogInformation(
            "Deterministic matching: Score={Score}, Latency={Latency}ms, RequestId={RequestId}",
            score.Score, stopwatch.ElapsedMilliseconds, requestId.Value);

        return Task.FromResult(new MatchingResult(best, scored, score, stopwatch.Elapsed));
    }

    private List<EnrichedCandidate> HardFilterCandidates(
        List<EnrichedCandidate> candidates,
        ServiceRequest request)
    {
        var filtered = candidates.Where(c => c.HasRequiredComponents).ToList();

        if (request.IsPriority)
        {
            filtered = filtered.Where(c => c.ResponseTimeMinutesAvg <= 60).ToList();
        }

        return filtered;
    }

    private IReadOnlyList<ScoredCandidate> ScoreDeterministically(
        List<EnrichedCandidate> candidates,
        ServiceRequest request)
    {
        var scored = new List<ScoredCandidate>();

        foreach (var candidate in candidates)
        {
            var distanceScore = Math.Max(0, 1.0 - (candidate.DistanceKm / MaxDistanceKm));
            var ratingScore = candidate.Rating / 5.0;
            var experienceScore = Math.Min(1.0, candidate.ExperienceYears / 10.0);
            var responseTimeScore = Math.Max(0, 1.0 - (candidate.ResponseTimeMinutesAvg / (double)MaxResponseTimeMinutes));
            var iotScore = candidate.IsIoTCertified ? 1.0 : 0.0;

            var totalScore = (distanceScore * DistanceWeight) +
                             (ratingScore * RatingWeight) +
                             (experienceScore * ExperienceWeight) +
                             (responseTimeScore * ResponseTimeWeight) +
                             (iotScore * IoTBonusWeight);

            totalScore = Math.Clamp(totalScore, 0.0, 1.0);

            var reasoning = $"Distance: {candidate.DistanceKm:F1}km ({distanceScore:F2}), " +
                            $"Rating: {candidate.Rating:F1}/5 ({ratingScore:F2}), " +
                            $"Experience: {candidate.ExperienceYears}y ({experienceScore:F2}), " +
                            $"Response: {candidate.ResponseTimeMinutesAvg}min ({responseTimeScore:F2}), " +
                            $"IoT: {(candidate.IsIoTCertified ? "Yes" : "No")} ({iotScore:F2})";

            scored.Add(new ScoredCandidate(candidate.TechnicianId, totalScore, reasoning));
        }

        return scored;
    }
}
