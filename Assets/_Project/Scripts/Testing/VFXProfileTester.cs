using UnityEngine;

public class VFXProfileTester : MonoBehaviour
{
    [SerializeField] private ModularVFXApplier applier;
    [SerializeField] private ElementVFXProfile profile1;
    [SerializeField] private ElementVFXProfile profile2;

    private void Update()
    {
        if (Input.GetKeyDown(KeyCode.Alpha1))
        {
            applier.ApplyProfile(profile1);
        }
        else if (Input.GetKeyDown(KeyCode.Alpha2))
        {
            applier.ApplyProfile(profile2);
        }
    }
}