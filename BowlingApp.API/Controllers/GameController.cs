using BowlingApp.API.Data;
using BowlingApp.API.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BowlingApp.API.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class GameController : ControllerBase
    {
        private readonly BowlingContext _context;

        public GameController(BowlingContext context)
        {
            _context = context;
        }

        // POST: api/Game
        // Create a new game with players
        [HttpPost]
        public async Task<ActionResult<Game>> CreateGame([FromBody] List<string> playerNames)
        {
            var game = new Game
            {
                DatePlayed = DateTime.Now,
                IsFinished = false
            };

            foreach (var name in playerNames)
            {
                var player = new Player { Name = name };
                
                for (int i = 1; i <= 10; i++)
                {
                    player.Frames.Add(new Frame { FrameNumber = i });
                }
                
                game.Players.Add(player);
            }

            _context.Games.Add(game);
            await _context.SaveChangesAsync();

            return CreatedAtAction(nameof(GetGame), new { id = game.Id }, game);
        }

        // GET: api/Game/5
        // Get game details and current scores
        [HttpGet("{id}")]
        public async Task<ActionResult<Game>> GetGame(int id)
        {
            var game = await _context.Games
                .Include(g => g.Players)
                    .ThenInclude(p => p.Frames)
                .FirstOrDefaultAsync(g => g.Id == id);

            if (game == null)
            {
                return NotFound();
            }

            foreach (var player in game.Players)
            {
                player.Frames = player.Frames.OrderBy(f => f.FrameNumber).ToList();
            }

            return game;
        }

        // POST: api/Game/5/roll
        // Record a roll for a specific player
        [HttpPost("{gameId}/roll")]
        public async Task<IActionResult> Roll(int gameId, [FromBody] RollRequest request)
        {
            var game = await _context.Games
                .Include(g => g.Players)
                    .ThenInclude(p => p.Frames)
                .FirstOrDefaultAsync(g => g.Id == gameId);

            if (game == null)
            {
                return NotFound("Game not found");
            }

            var player = game.Players.FirstOrDefault(p => p.Id == request.PlayerId);
            if (player == null)
            {
                return NotFound("Player not found");
            }

            var frames = player.Frames.OrderBy(f => f.FrameNumber).ToList();
            var currentFrame = frames.FirstOrDefault(f => 
                (f.FrameNumber < 10 && (!f.Roll1.HasValue || (!f.Roll2.HasValue && f.Roll1.Value != 10))) ||
                (f.FrameNumber == 10 && (!f.Roll1.HasValue || !f.Roll2.HasValue || (IsStrikeOrSpare10thFrame(f) && !f.Roll3.HasValue)))
            );

            if (currentFrame == null)
            {
                return BadRequest("Game is complete for this player");
            }

            if (!currentFrame.Roll1.HasValue)
            {
                currentFrame.Roll1 = request.Pins;
            }
            else if (!currentFrame.Roll2.HasValue)
            {
                currentFrame.Roll2 = request.Pins;
            }
            else if (currentFrame.FrameNumber == 10 && !currentFrame.Roll3.HasValue)
            {
                currentFrame.Roll3 = request.Pins;
            }

            CalculateScores(frames);

            await _context.SaveChangesAsync();

            return Ok();
        }

        private bool IsStrikeOrSpare10thFrame(Frame frame)
        {
            if (frame.FrameNumber != 10) return false;
            if (frame.Roll1 == 10) return true;
            if (frame.Roll1.HasValue && frame.Roll2.HasValue && frame.Roll1.Value + frame.Roll2.Value == 10) return true;
            return false;
        }

        private void CalculateScores(List<Frame> frames)
        {
            int cumulativeScore = 0;

            for (int i = 0; i < frames.Count; i++)
            {
                var frame = frames[i];

                if (frame.FrameNumber < 10)
                {
                    if (frame.Roll1 == 10)
                    {
                        if (CanCalculateStrikeScore(frames, i))
                        {
                            int bonus = GetNextTwoRolls(frames, i);
                            frame.Score = cumulativeScore + 10 + bonus;
                            cumulativeScore = frame.Score.Value;
                        }
                        else
                        {
                            frame.Score = null;
                        }
                    }
                    else if (frame.Roll1.HasValue && frame.Roll2.HasValue)
                    {
                        if (frame.Roll1.Value + frame.Roll2.Value == 10)
                        {
                            if (CanCalculateSpareScore(frames, i))
                            {
                                int bonus = GetNextOneRoll(frames, i);
                                frame.Score = cumulativeScore + 10 + bonus;
                                cumulativeScore = frame.Score.Value;
                            }
                            else
                            {
                                frame.Score = null;
                            }
                        }
                        else
                        {
                            frame.Score = cumulativeScore + frame.Roll1.Value + frame.Roll2.Value;
                            cumulativeScore = frame.Score.Value;
                        }
                    }
                    else
                    {
                        frame.Score = null;
                    }
                }
                else
                {
                    if (frame.Roll1.HasValue && frame.Roll2.HasValue)
                    {
                        int total = frame.Roll1.Value + frame.Roll2.Value;
                        
                        if (frame.Roll1.Value == 10)
                        {
                            total += frame.Roll2.Value;
                            if (frame.Roll3.HasValue)
                            {
                                total = frame.Roll1.Value + frame.Roll2.Value + frame.Roll3.Value;
                                frame.Score = cumulativeScore + total;
                            }
                            else
                            {
                                frame.Score = null;
                            }
                        }
                        else if (frame.Roll1.Value + frame.Roll2.Value == 10)
                        {
                            if (frame.Roll3.HasValue)
                            {
                                total = frame.Roll1.Value + frame.Roll2.Value + frame.Roll3.Value;
                                frame.Score = cumulativeScore + total;
                            }
                            else
                            {
                                frame.Score = null;
                            }
                        }
                        else
                        {
                            frame.Score = cumulativeScore + total;
                        }
                        
                        if (frame.Score.HasValue)
                        {
                            cumulativeScore = frame.Score.Value;
                        }
                    }
                    else
                    {
                        frame.Score = null;
                    }
                }
            }
        }

        private bool CanCalculateStrikeScore(List<Frame> frames, int currentIndex)
        {
            if (currentIndex + 1 < frames.Count)
            {
                var nextFrame = frames[currentIndex + 1];
                
                if (nextFrame.Roll1.HasValue)
                {
                    if (nextFrame.Roll1.Value == 10 && nextFrame.FrameNumber < 10)
                    {
                        if (currentIndex + 2 < frames.Count)
                        {
                            return frames[currentIndex + 2].Roll1.HasValue;
                        }
                    }
                    else
                    {
                        return nextFrame.Roll2.HasValue;
                    }
                }
            }
            return false;
        }

        private bool CanCalculateSpareScore(List<Frame> frames, int currentIndex)
        {
            if (currentIndex + 1 < frames.Count)
            {
                return frames[currentIndex + 1].Roll1.HasValue;
            }
            return false;
        }

        private int GetNextTwoRolls(List<Frame> frames, int currentIndex)
        {
            var nextFrame = frames[currentIndex + 1];
            
            if (nextFrame.Roll1.Value == 10 && nextFrame.FrameNumber < 10)
            {
                if (currentIndex + 2 < frames.Count)
                {
                    return nextFrame.Roll1.Value + frames[currentIndex + 2].Roll1.Value;
                }
            }
            
            return nextFrame.Roll1.Value + nextFrame.Roll2.Value;
        }

        private int GetNextOneRoll(List<Frame> frames, int currentIndex)
        {
            return frames[currentIndex + 1].Roll1.Value;
        }
    }

    public class RollRequest
    {
        public int PlayerId { get; set; }
        public int Pins { get; set; }
    }
}
