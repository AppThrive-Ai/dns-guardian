namespace DnsGuardian.Core.Windowing;

/// <summary>
/// The way from Home to the page that is shown: Home, the pages opened on the way, and
/// the page itself. Back and the breadcrumb at the top of a page both go by it, so that
/// they always agree (owner, 2026-12-12).
/// </summary>
/// <remarks>
/// The window keeps one list: the pages behind the current page, without Home. This
/// class only reads and shortens that list. It shows nothing and changes nothing else.
/// </remarks>
public static class PageTrail
{
    /// <summary>
    /// The steps of the breadcrumb, in order: Home, the pages behind the current page,
    /// and the current page last. On Home there is one step.
    /// </summary>
    /// <param name="home">The first page.</param>
    /// <param name="pagesBehindCurrentPage">The pages Back leads through before Home, oldest first.</param>
    /// <param name="currentPage">The page that is shown.</param>
    public static IReadOnlyList<TPage> ListSteps<TPage>(TPage home, IReadOnlyList<TPage> pagesBehindCurrentPage, TPage currentPage)
        where TPage : notnull
    {
        ArgumentNullException.ThrowIfNull(pagesBehindCurrentPage);

        if (EqualityComparer<TPage>.Default.Equals(currentPage, home))
        {
            return [home];
        }

        return [home, .. pagesBehindCurrentPage, currentPage];
    }

    /// <summary>
    /// Goes back to an earlier step of <see cref="ListSteps"/>: says which page to show,
    /// and takes that page and every later one off the list of pages behind. Back is the
    /// same with the step just before the current page (<see cref="IndexOfStepBehind"/>).
    /// </summary>
    /// <param name="home">The first page.</param>
    /// <param name="pagesBehindCurrentPage">The pages behind the current page, oldest first. Shortened by this call.</param>
    /// <param name="stepIndex">The step to go back to: 0 for Home, 1 for the first page behind, and so on.</param>
    /// <param name="pageToShow">The page of that step.</param>
    /// <returns>
    /// False, with the list untouched, when the step is the current page or there is no
    /// such step: the last step of a breadcrumb is not a link.
    /// </returns>
    public static bool TryGoBackTo<TPage>(TPage home, List<TPage> pagesBehindCurrentPage, int stepIndex, out TPage pageToShow)
        where TPage : notnull
    {
        ArgumentNullException.ThrowIfNull(pagesBehindCurrentPage);

        pageToShow = home;
        if (stepIndex < 0 || stepIndex > pagesBehindCurrentPage.Count)
        {
            return false;
        }

        if (stepIndex == 0)
        {
            pagesBehindCurrentPage.Clear();
            return true;
        }

        pageToShow = pagesBehindCurrentPage[stepIndex - 1];
        pagesBehindCurrentPage.RemoveRange(stepIndex - 1, pagesBehindCurrentPage.Count - (stepIndex - 1));
        return true;
    }

    /// <summary>The step Back leads to: the one just before the current page.</summary>
    /// <param name="pagesBehindCurrentPage">The pages behind the current page.</param>
    public static int IndexOfStepBehind<TPage>(IReadOnlyList<TPage> pagesBehindCurrentPage)
    {
        ArgumentNullException.ThrowIfNull(pagesBehindCurrentPage);
        return pagesBehindCurrentPage.Count;
    }
}
