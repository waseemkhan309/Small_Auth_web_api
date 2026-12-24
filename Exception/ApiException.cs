namespace Auth_web_api.Exception
{
    public abstract class ApiException : System.Exception
    {
        public int StatusCode { get; }

        public IReadOnlyDictionary<string, string[]>? Errors { get; }

        protected ApiException(
            string message,
            int statusCode,
            IReadOnlyDictionary<string, string[]>? errors = null)
            : base(message)
        {
            StatusCode = statusCode;
            Errors = errors;
        }
    }
}
