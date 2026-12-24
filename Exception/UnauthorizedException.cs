namespace Auth_web_api.Exception
{
    public class UnauthorizedException : ApiException
    {
        public UnauthorizedException(string message = "Unauthorized.")
            : base(message, StatusCodes.Status401Unauthorized)
        {
        }
    }
}
