using UnityEngine;

public sealed class WaterUnderwaterShowcase : MonoBehaviour
{
    public Camera viewCamera;
    public WaterBody pool;
    public WaterBody box;
    public WaterBody sphere;
    public WaterBody ocean;
    public Transform swimmer;
    public Transform floatMarker;
    public Light sun;
    public WaterBubbleEmitter diverBubbles;
    public WaterBubbleEmitter seabedBubbles;
    public WaterUnderwaterProfile realisticPoolProfile;
    public Material[] planeStyles;
    public Material[] volumeStyles;
    public bool playTour = true;

    float time;
    int lastRipple = -1;
    float lastBubbleTime = -1;
    int lastBreath = -1;
    int emittedThisBreath;

    void Update()
    {
        if (!playTour) return;
        time += Time.deltaTime;
        int shot = (int)(time / 8f);
        Pose(shot % 5, time % 8f / 8f, (shot / 5) % planeStyles.Length);
        AdvanceBubbles(time);
    }

    public void Pose(int shot, float progress, int style = 0, bool interact = true)
    {
        pool.gameObject.SetActive(shot < 3 || shot == 5);
        box.gameObject.SetActive(shot == 3);
        sphere.gameObject.SetActive(shot == 3);
        ocean.gameObject.SetActive(shot == 4);
        pool.GetComponent<MeshRenderer>().sharedMaterial = planeStyles[style];
        pool.profile = style == 0 ? realisticPoolProfile : null;
        box.GetComponent<MeshRenderer>().sharedMaterial = volumeStyles[style];
        sphere.GetComponent<MeshRenderer>().sharedMaterial = volumeStyles[style];
        ocean.GetComponent<MeshRenderer>().sharedMaterial = planeStyles[style];

        swimmer.position = shot == 2
            ? new Vector3(Mathf.Lerp(-4f, 3f, progress), Mathf.Lerp(.6f, -1.7f, Mathf.SmoothStep(0f, 1f, progress * 2f)), .2f)
            : new Vector3(Mathf.Sin(progress * 3.4f) * 2f, -1.65f, 0f);
        swimmer.rotation = Quaternion.Euler(5f * Mathf.Sin(progress * 13f), -20f, -65f);
        diverBubbles.transform.position = swimmer.TransformPoint(new Vector3(.12f, .94f, -.21f));
        if (shot == 2 && progress is > .2f and < .65f && interact)
        {
            int interval = Mathf.FloorToInt(progress * 14f);
            if (interval != lastRipple)
            {
                pool.AddDisturbance(new Vector3(swimmer.position.x, 0f, .2f), .13f, 2.1f);
                lastRipple = interval;
            }
        }
        else lastRipple = -1;

        if (floatMarker && WaterBody.TrySample(floatMarker.position - Vector3.up * .3f, out var sample) && sample.HasSurface)
        {
            var drift = Application.isPlaying ? sample.CurrentVelocity * Time.deltaTime : Vector3.zero;
            floatMarker.position = sample.SurfacePosition + Vector3.up * .04f + drift;
        }
        sun.transform.rotation = Quaternion.Euler(51f + (shot == 1 ? progress * 20f : 0f), -32f + progress * 28f, 0);

        Vector3 position, target;
        switch (shot)
        {
            case 1:
                position = new Vector3(-3.7f, -2.4f, -5.2f);
                target = new Vector3(1.2f, -1.4f, 3f);
                break;
            case 2:
                position = new Vector3(-2.5f + progress * 2f, -.72f, -5.6f);
                target = new Vector3(0f, -.5f, .4f);
                break;
            case 3:
                position = new Vector3(Mathf.Lerp(-17f, -1f, progress), -1.65f, 0f);
                target = position + new Vector3(5f, .45f, 2f);
                break;
            case 4:
                position = new Vector3(1f, Mathf.Lerp(1.35f, -2.4f, progress), -5f);
                target = new Vector3(4f, -.25f + progress * 1.8f, 7f);
                break;
            case 5:
                position = new Vector3(-.7f + progress * 1.3f, -1.95f, -3.5f);
                target = new Vector3(swimmer.position.x * .44f, -.9f, .5f);
                break;
            default:
                position = new Vector3(-2.8f + progress * .9f, Mathf.Lerp(2.3f, -2.65f, progress), -6.8f);
                target = new Vector3(1.65f, Mathf.Lerp(-1.1f, 3.2f, progress), 3.3f);
                break;
        }
        viewCamera.transform.SetPositionAndRotation(position, Quaternion.LookRotation(target - position));
        if (shot == 4) ocean.GetComponent<WaterOceanGrid>().UpdateGrid(position);
    }

    public void AdvanceBubbles(float captureTime)
    {
        if (lastBubbleTime < 0f || captureTime < lastBubbleTime)
        {
            diverBubbles.Clear();
            seabedBubbles.Clear();
            lastBreath = -1;
            for (int i = 0; i < 24; i++)
            {
                diverBubbles.Advance(1f / 24f);
                seabedBubbles.Advance(1f / 24f);
            }
            lastBubbleTime = captureTime;
        }
        const float breathInterval = 2.6f;
        int breath = Mathf.FloorToInt(captureTime / breathInterval);
        if (breath != lastBreath)
        {
            lastBreath = breath;
            emittedThisBreath = 0;
        }
        int bubblesThisBreath = breath % 2 == 0 ? 4 : 3;
        float exhaleTime = captureTime - breath * breathInterval;
        int due = Mathf.Min(bubblesThisBreath, 1 + Mathf.FloorToInt(exhaleTime / .09f));
        if (due > emittedThisBreath)
        {
            diverBubbles.EmitBurst(due - emittedThisBreath);
            emittedThisBreath = due;
        }
        float delta = Mathf.Min(captureTime - lastBubbleTime, .12f);
        diverBubbles.Advance(delta);
        seabedBubbles.Advance(delta);
        lastBubbleTime = captureTime;
    }
}
