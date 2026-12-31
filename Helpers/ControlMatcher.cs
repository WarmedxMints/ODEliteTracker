using ODEliteTracker.Models.Settings;

namespace ODEliteTracker.Helpers
{
    /// <summary>
    /// Works out what a press is for, when some need another button held. One with another held comes before one without.
    /// A button that is also held for others can't be told apart until it is let go, so it waits for that.
    /// </summary>
    public sealed class ControlMatcher<T>(Func<IEnumerable<(T Action, ControlInput Input)>> getInputs) where T : class
    {
        private readonly HashSet<ControlInput> waiting = [];

        /// <param name="button">Without anything held with it.</param>
        /// <returns>What to do, or null for nothing.</returns>
        public T? Press(ControlInput button, Func<ControlInput, bool> isHeld)
        {
            var inputs = getInputs().ToList();

            foreach (var (action, input) in inputs)
            {
                if (input.Modifier is not { } modifier || input.Main != button || !isHeld(modifier))
                    continue;

                waiting.Remove(modifier);
                return action;
            }

            if (inputs.Any(x => x.Input.Modifier == button))
            {
                waiting.Add(button);
                return null;
            }
            return inputs.FirstOrDefault(x => x.Input == button).Action;
        }

        /// <returns>What to do, or null for nothing.</returns>
        public T? Release(ControlInput button) => waiting.Remove(button) ? getInputs().FirstOrDefault(x => x.Input == button).Action : null;

        public void Clear() => waiting.Clear();
    }
}
