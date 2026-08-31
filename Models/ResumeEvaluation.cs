using System;

namespace ResumeScreeningAPI.Models
{
    public class ResumeEvaluation
    {
        public int Id { get; set; }
        public int CandidateId { get; set; } 
        public string ResumeText { get; set; } = string.Empty;
        public string ScoreResultJson { get; set; } = string.Empty; 
        public DateTime UploadedAt { get; set; } = DateTime.UtcNow;
    }
}