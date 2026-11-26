using ODEliteTracker.ViewModels.Interfaces;
using ODMVVM.ViewModels;

namespace ODEliteTracker.ViewModels.ModelViews
{
    public abstract class ViewContainer : ODObservableObject
    {
        protected List<IContainerUser> containerUsers = [];

        public virtual void Initialise(IContainerUser user)
        {
            if (containerUsers.Contains(user))
            {
                return;
            }

            var shouldInitialise = containerUsers.Count == 0;

            containerUsers.Add(user);

            if (!shouldInitialise)
                return;

            Initialise();
        }

        protected abstract void Initialise();

        public virtual void Dispose(IContainerUser user)
        {
            if (!containerUsers.Contains(user))
            {
                return;
            }
            containerUsers.Remove(user);

            var shouldDispose = containerUsers.Count == 0;

            if (!shouldDispose)
                return;

            Dispose();
        }

        protected abstract void Dispose();
    }
}
