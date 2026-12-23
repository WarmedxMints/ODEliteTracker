using ODEliteTracker.Models.Settings;
using ODEliteTracker.ViewModels.PopOuts;
using ODMVVM.ViewModels;

namespace ODEliteTracker.Stores
{
    public sealed partial class SettingsStore
    {
        public List<PopOutParams> GetCommanderPopOutParams(int commanderId)
        {
            if (PopOutParams.TryGetValue(commanderId, out var outParams))
            {
                return outParams;
            }
            var list = new List<PopOutParams>();

            if (PopOutParams.TryAdd(commanderId, list))
            {
                return list;
            }
            return [];
        }

        public PopOutParams GetParams(PopOutViewModel popOut, int knownCount, int commanderId)
        {
            var popOutParams = GetCommanderPopOutParams(commanderId);

            var count = popOutParams.Count(x => x.Type == popOut.GetType());

            if (count == 0)
            {
                var ret = Models.Settings.PopOutParams.CreateParams(popOut, 1, true);
                popOutParams.Add(ret);
                return ret;
            }

            if (knownCount > 0)
            {
                var known = popOutParams.FirstOrDefault(x => x.Type == popOut.GetType() && x.Count == knownCount);

                if (known != null)
                {
                    return known;
                }
            }
            var haveParams = popOutParams.FirstOrDefault(x => x.Type == popOut.GetType() && x.Active == false);

            if (haveParams != null)
            {
                haveParams.Active = true;
                return haveParams;
            }

            haveParams = Models.Settings.PopOutParams.CreateParams(popOut, count + 1, true);
            popOutParams.Add(haveParams);
            PopOutParams.TryAdd(commanderId, popOutParams);
            return haveParams;
        }

        public void SaveParams(PopOutViewModel popOut, bool active, int commanderId)
        {
            var popOutParams = GetCommanderPopOutParams(commanderId);

            var known = popOutParams.FirstOrDefault(x => x.Type == popOut.GetType() && x.Count == popOut.Count);

            if (known != null)
            {
                known.UpdateParams(popOut, active);
                return;
            }

            known = Models.Settings.PopOutParams.CreateParams(popOut, popOut.Count, active);
            popOutParams.Add(known);
            PopOutParams.TryAdd(commanderId, popOutParams);
        }

        internal ODWindowPosition GetAdditionWindowPostion(string? v)
        {
            if (string.IsNullOrEmpty(v))
                return new();
            if (AdditionalWindowPositions.TryGetValue(v, out var position))
            {
                return position;
            }
            ;

            var pos = new ODWindowPosition();
            ODWindowPosition.ResetWindowPosition(pos);
            AdditionalWindowPositions.TryAdd(v, pos);
            return pos;
        }
    }
}
