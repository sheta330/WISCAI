namespace Wisc.Mind.API.Src.Utility
{
    public static class CustomeMethods
    {
        public static bool Contains(List<string> strings, string text)
        {
            foreach (string s in strings)
            {
                if (s == text)
                {
                    return true;
                }
            }
            return false;
        }
    }
}
