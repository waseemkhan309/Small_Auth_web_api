namespace Auth_web_api.Exception
{
    public class ConflictException : ApiException
    {
        public ConflictException(string message = "Conflict.")
            : base(message, StatusCodes.Status409Conflict)
        {
        }
    }
}
