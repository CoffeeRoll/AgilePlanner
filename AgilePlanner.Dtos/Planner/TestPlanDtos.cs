using System;
using System.Collections.Generic;

namespace AgilePlanner.Dtos.Planner
{
    /// <summary>
    /// A reusable set of test steps from the project's library.
    /// </summary>
    public class TestStepTemplateDto
    {
        public long Id { get; set; }
        public long ProjectId { get; set; }
        public int Number { get; set; }

        /// <summary>
        /// Display ref, e.g. "SET-2".
        /// </summary>
        public string RefCode { get; set; } = string.Empty;

        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// Steps as JSON ([{"description":"...","expectedResult":"...","notes":"...",
        /// "imageDataUrl":"..."}, ...]); opaque to the server.
        /// </summary>
        public string StepsJson { get; set; } = "[]";

        /// <summary>
        /// Number of test plans that REFERENCE this set (live links - copied-in uses
        /// don't count). The blast radius when editing the set. Enriched on LIST responses.
        /// </summary>
        public int UsedByPlanCount { get; set; }

        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }
        public string CreatedByName { get; set; } = string.Empty;
    }

    public class CreateTestStepTemplateDto
    {
        public long ProjectId { get; set; }
        public required string Name { get; set; }
        public required string StepsJson { get; set; }
    }

    public class UpdateTestStepTemplateDto
    {
        public required string Name { get; set; }
        public required string StepsJson { get; set; }
    }

    public class TestPlanStepDto
    {
        public long Id { get; set; }
        public int Position { get; set; }
        public string Description { get; set; } = string.Empty;
        public string ExpectedResult { get; set; } = string.Empty;
        public string? Notes { get; set; }
        public string? ImageDataUrl { get; set; }

        /// <summary>
        /// When set, this entry references a reusable set (its steps are pulled live
        /// and shown read-only in the plan); the content fields above are empty. The client
        /// resolves the set's name/steps from the project's loaded library.
        /// </summary>
        public long? TestStepTemplateId { get; set; }
    }

    public class TestPlanDto
    {
        public long Id { get; set; }
        public long ProjectId { get; set; }
        public int Number { get; set; }

        /// <summary>
        /// Display ref, e.g. "TST-3".
        /// </summary>
        public string RefCode { get; set; } = string.Empty;

        public string Title { get; set; } = string.Empty;

        /// <summary>
        /// Markdown preamble: purpose, preconditions, environment.
        /// </summary>
        public string Body { get; set; } = string.Empty;

        public string Status { get; set; } = "draft";
        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }
        public string CreatedByName { get; set; } = string.Empty;

        // ---- browse-list enrichment (populated on LIST responses; default/null on single GETs) ----

        /// <summary>
        /// Effective step count (referenced sets expanded to their current size).
        /// </summary>
        public int StepCount { get; set; }

        /// <summary>
        /// How many times this plan has been run.
        /// </summary>
        public int RunCount { get; set; }

        /// <summary>
        /// The latest run's status, or null if never run.
        /// </summary>
        public string? LastRunStatus { get; set; }

        /// <summary>
        /// The latest run's start time, or null if never run.
        /// </summary>
        public DateTime? LastRunAt { get; set; }

        /// <summary>
        /// Ordered steps. Null on LIST responses (steps carry images and get heavy);
        /// populated on single-plan GETs.
        /// </summary>
        public List<TestPlanStepDto>? Steps { get; set; }
    }

    public class CreateTestPlanDto
    {
        public long ProjectId { get; set; }
        public required string Title { get; set; }
        public string? Body { get; set; }
        public string? Status { get; set; }
    }

    public class UpdateTestPlanDto
    {
        public required string Title { get; set; }
        public string Body { get; set; } = string.Empty;
        public string Status { get; set; } = "draft";
    }

    /// <summary>
    /// One entry in a bulk steps save; Id null = new. Order = array order. Set
    /// <see cref="TestStepTemplateId"/> to save a REFERENCE to a reusable set (content fields
    /// then ignored); leave it null for an inline step.
    /// </summary>
    public class SaveTestPlanStepDto
    {
        public long? Id { get; set; }
        public string Description { get; set; } = string.Empty;
        public string ExpectedResult { get; set; } = string.Empty;
        public string? Notes { get; set; }
        public string? ImageDataUrl { get; set; }
        public long? TestStepTemplateId { get; set; }
    }

    /// <summary>
    /// Replaces a plan's step list: existing ids are updated, missing ids removed,
    /// null ids added - the editor always saves the whole ordered list.
    /// </summary>
    public class SaveTestPlanStepsDto
    {
        public List<SaveTestPlanStepDto> Steps { get; set; } = new();
    }

    // ---- Test runs ----

    public class TestRunStepDto
    {
        public long Id { get; set; }
        public int Position { get; set; }
        public string Description { get; set; } = string.Empty;
        public string ExpectedResult { get; set; } = string.Empty;
        public string? ImageDataUrl { get; set; }

        /// <summary>
        /// "pending", "passed", "failed", "partial", "skipped".
        /// </summary>
        public string Status { get; set; } = "pending";

        public string? Notes { get; set; }
    }

    public class TestRunDto
    {
        public long Id { get; set; }
        public long TestPlanId { get; set; }
        public long ProjectId { get; set; }
        public int Number { get; set; }

        /// <summary>
        /// Display ref, e.g. "RUN-4".
        /// </summary>
        public string RefCode { get; set; } = string.Empty;

        /// <summary>
        /// The plan's ref/title, for headers and lists.
        /// </summary>
        public string PlanRefCode { get; set; } = string.Empty;
        public string PlanTitle { get; set; } = string.Empty;

        /// <summary>
        /// "in-progress", "passed", "failed", "partial", "aborted".
        /// </summary>
        public string Status { get; set; } = "in-progress";

        public DateTime StartedAt { get; set; }
        public DateTime? CompletedAt { get; set; }
        public string? Notes { get; set; }
        public string CreatedByName { get; set; } = string.Empty;

        /// <summary>
        /// Null on LIST responses; populated on single-run GETs.
        /// </summary>
        public List<TestRunStepDto>? Steps { get; set; }
    }

    public class CreateTestRunDto
    {
        public long TestPlanId { get; set; }
    }

    public class UpdateTestRunDto
    {
        /// <summary>
        /// Leaving "in-progress" stamps CompletedAt; returning to it clears it.
        /// </summary>
        public required string Status { get; set; }

        public string? Notes { get; set; }
    }

    public class UpdateTestRunStepDto
    {
        public required string Status { get; set; }
        public string? Notes { get; set; }
    }
}
