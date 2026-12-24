namespace Auth_web_api.Exception
{
    public class BadRequestException : ApiException
    {
        public BadRequestException(
            string message = "Invalid request.",
            IReadOnlyDictionary<string, string[]>? errors = null)
            : base(message, StatusCodes.Status400BadRequest, errors)
        {
        }
    }
}
