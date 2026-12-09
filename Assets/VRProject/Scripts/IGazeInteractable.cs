namespace VRProject
{
    /// <summary>
    /// Contract for 3D objects that respond to Gaze focus and activation (Dwell or Interact button).
    /// </summary>
    public interface IGazeInteractable
    {
        void OnGazeEnter();
        void OnGazeExit();
        void OnGazeActivate();
    }
}
