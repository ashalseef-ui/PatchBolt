// How one PC's job ended. Decisions use these values; Text is only for people.
// The order matters: the worst state wins.
enum JobState { Done, Incomplete, Failed }

record JobResult(string Text, JobState State = JobState.Done)
{
    public bool RestartNeeded { get; init; }
    public bool RestartStarted { get; init; }   // a restart was sent, verification still has to follow
    public bool PreCheckSkipped { get; init; }  // nothing was sent to the PC

    public static JobResult Done(string text) => new(text);
    public static JobResult Incomplete(string text) => new(text, JobState.Incomplete);
    public static JobResult Failed(string text) => new(text, JobState.Failed);

    // Adds a line. The state can get worse, never better.
    public JobResult Add(string line, JobState state = JobState.Done) => this with { Text = Text + line, State = state > State ? state : State };
}
