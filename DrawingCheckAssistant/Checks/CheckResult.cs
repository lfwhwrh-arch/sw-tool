namespace DrawingCheckAssistant.Checks
{
    public sealed class CheckResult
    {
        public CheckResult(string id, Severity severity, string title, string message, string location)
        {
            Id = id;
            Severity = severity;
            Title = title;
            Message = message;
            Location = location;
        }

        public string Id { get; private set; }

        public Severity Severity { get; private set; }

        public string Title { get; private set; }

        public string Message { get; private set; }

        public string Location { get; private set; }
    }
}
