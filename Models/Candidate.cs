using System.Collections.Generic;

namespace ResumeScreeningAPI.Models
{
    public class Candidate
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        
        // Made nullable to prevent 'NOT NULL constraint failed: Candidates.Phone'
        public string? Phone { get; set; } 
        
        // One Candidate can have multiple evaluations over time
        public List<ResumeEvaluation> Evaluations { get; set; } = new();
    }
}