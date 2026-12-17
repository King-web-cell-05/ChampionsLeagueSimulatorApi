using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ChampionsLeagueSimulatorAPI.Services;
using ChampionsLeagueSimulatorAPI.DTOs;

namespace ChampionsLeagueSimulatorAPI.Controllers;

[ApiController]
[Authorize]
[Route("api/[controller]")]
public class StandingsController : ControllerBase
{
    private readonly TableService _tableService;

    public StandingsController(TableService tableService)
    {
        _tableService = tableService;
    }

    [HttpGet("{competitionId:guid}")]
    public async Task<IActionResult> GetStandings(Guid competitionId)
    {
        List<StandingDto> standings;

        try
        {
            // TableService verifies that the caller owns the competition.
            standings = await _tableService.GenerateTable(competitionId);
        }
        catch (KeyNotFoundException)
        {
            return NotFound(new { message = "Competition not found." });
        }
        catch (ArgumentException)
        {
            return BadRequest(new { message = "Invalid competition ID." });
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { message = ex.Message });
        }

        if (!standings.Any())
        {
            return Ok(new
            {
                message = "No standings yet.",
                data = new List<StandingDto>()
            });
        }

        return Ok(standings);
    }
}