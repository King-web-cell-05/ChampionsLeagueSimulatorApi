using ChampionsLeagueSimulatorAPI.Data;
using Microsoft.EntityFrameworkCore;

namespace ChampionsLeagueSimulatorAPI.Services;

public class CompetitionService
{
    private readonly AppDbContext _context;

    public CompetitionService(AppDbContext context)
    {
        _context = context;
    }

    public async Task RemoveTeamFromCompetition(Guid competitionId, Guid teamId)
    {
        // Remove from CompetitionTeams
        var entry = await _context.CompetitionTeams
            .FirstOrDefaultAsync(ct =>
                ct.CompetitionId == competitionId &&
                ct.TeamId == teamId);

        if (entry == null)
            throw new KeyNotFoundException("Team is not registered in this competition.");

        var matches = await _context.Matches
            .Where(m => m.CompetitionId == competitionId &&
                       (m.HomeTeamId == teamId || m.AwayTeamId == teamId))
            .ToListAsync();

        // Completed results are never deleted as a side effect.
        if (matches.Any(m => m.IsPlayed))
            throw new InvalidOperationException(
                "This club has completed matches and cannot be removed from the competition.");

        _context.CompetitionTeams.Remove(entry);

        // Remove the unplayed fixtures involving this team
        _context.Matches.RemoveRange(matches);

        await _context.SaveChangesAsync();
    }
}