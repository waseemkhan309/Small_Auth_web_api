namespace Auth_web_api.Exception
{
    public class NotFoundException : ApiException
    {
        public NotFoundException(string message = "Resource not found.")
            : base(message, StatusCodes.Status404NotFound)
        {
        }
    }
}
