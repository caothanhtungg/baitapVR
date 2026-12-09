namespace ORBITAL.Gaze
{
    /// <summary>
    /// Explicit contract for 3D gameplay objects that can be detected and activated via ORBITAL gaze interaction.
    /// Kept intentionally minimal and signature-compatible with legacy <c>VRProject.IGazeInteractable</c>.
    /// </summary>
    public interface IOrbitalGazeInteractable
    {
        void OnGazeEnter();
        void OnGazeExit();
        void OnGazeActivate();
    }
}
