namespace Auth_web_api.Exception
{
    public class ForbiddenException : ApiException
    {
        public ForbiddenException(string message = "Forbidden.")
            : base(message, StatusCodes.Status403Forbidden)
        {
        }
    }
}
