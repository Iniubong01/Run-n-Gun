
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using DG.Tweening;
using PlayerControllers;
using TMPro;


[System.Serializable]
public class CharacterEquipment
{
    public GameObject[] characterObjects;
}

[System.Serializable]
public class GunEquipment
{
    public GameObject[] gunObjects;
}

public class InfinitySpawner : MonoBehaviour
{
    [System.Serializable]
    public class ObjectPool
    {
        public GameObject[] prefabs;

        [Min(0)] public int initialPoolSize = 5;
        [Min(0)] public int maxCount = 20;

        [HideInInspector]
        public int activeCount;
    }

    public static InfinitySpawner Instance;

    [Header("Object Pools")]
    [SerializeField] private ObjectPool poolA;
    [SerializeField] private ObjectPool poolB;

    [Header("Moving Target")]
    [SerializeField] private Transform target;

    [Header("Spawn Position")]
    [SerializeField] private float disA = 40f;
    [SerializeField] private float disB = 10f;

    [SerializeField] private float minZ = -12f;
    [SerializeField] private float maxZ = -2f;
    [SerializeField] private float spawnY = 2f;

    [Header("Spawn Intensity")]
    [SerializeField] private float initialSpawnInterval = 10f;
    [SerializeField] private float minimumSpawnInterval = 4f;

    [Tooltip("Time in seconds to reach maximum spawn intensity.")]
    [SerializeField] private float rampTime = 700f;

    [Tooltip("Controls how quickly spawn intensity increases.")]
    [SerializeField] private AnimationCurve rampCurve =
        AnimationCurve.Linear(0f, 0f, 1f, 1f);

    private readonly Dictionary<GameObject, Queue<GameObject>> prefabPools =
        new Dictionary<GameObject, Queue<GameObject>>();

    private readonly Dictionary<GameObject, Queue<GameObject>> instancePools =
        new Dictionary<GameObject, Queue<GameObject>>();

    private readonly Dictionary<GameObject, ObjectPool> objectPoolLookup =
        new Dictionary<GameObject, ObjectPool>();

    private readonly HashSet<GameObject> activeObjects =
        new HashSet<GameObject>();

    private Coroutine spawnCoroutine;

    private float elapsedRampTime;

    public int PoolAActiveCount => poolA.activeCount;
    public int PoolBActiveCount => poolB.activeCount;

    [Header("Reset Script References")]
    [SerializeField] private Enemy enemyScript;
    [SerializeField] private Obstacle explosiveScript;

    public float CurrentSpawnInterval
    {
        get
        {
            if (rampTime <= 0f)
                return minimumSpawnInterval;

            float progress = Mathf.Clamp01(elapsedRampTime / rampTime);

            float curveValue = rampCurve.Evaluate(progress);

            return Mathf.Lerp(
                initialSpawnInterval,
                minimumSpawnInterval,
                curveValue
            );
        }
    }

    [Header("Character Equipment")]
    [SerializeField] private CharacterEquipment[] characters;

    [Header("Gun Equipment")]
    [SerializeField] private GunEquipment[] guns;

    private const string CHARACTER_KEY = "EquippedCharacter";
    private const string GUN_KEY = "EquippedGun";


    [Header("Game Timer")]
    [SerializeField] private TextMeshProUGUI timerText;


    // LOADING UI
    [Header("Loading UI")]
    [SerializeField] private Slider progressBar;
    [SerializeField] private Text progressText;
    public CanvasGroup loadingCanvas;
    public float elapsedGameTime;


    // HUD
    [Header("Item HUD Quantity")]
    [SerializeField] private TextMeshProUGUI healthQuantityText;
    [SerializeField] private TextMeshProUGUI ammoQuantityText;
    [SerializeField] private TextMeshProUGUI extraLifeQuantityText;
    [SerializeField] private TextMeshProUGUI teleportQuantityText;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        
        InitializePool(poolA);
        InitializePool(poolB);
    }

    private void Start()
    {
        LoadEquippedItems();
        StartCoroutine(PlayIntroSequence());
        ResetSpawnRamp();

        UpdateItemHUD();
        UpdateTimerUI();
        StartSpawning();
    }

    #region Object Pooling and Spawning
    private void InitializePool(ObjectPool pool)
    {
        if (pool == null || pool.prefabs == null)
            return;

        foreach (GameObject prefab in pool.prefabs)
        {
            if (prefab == null || prefabPools.ContainsKey(prefab))
                continue;

            Queue<GameObject> objectQueue = new Queue<GameObject>();

            prefabPools.Add(prefab, objectQueue);

            for (int i = 0; i < pool.initialPoolSize; i++)
            {
                GameObject obj = Instantiate(prefab, transform);

                obj.SetActive(false);

                objectQueue.Enqueue(obj);

                instancePools.Add(obj, objectQueue);
                objectPoolLookup.Add(obj, pool);
            }
        }
    }

    public void StartSpawning()
    {
        if (spawnCoroutine != null)
            return;

        spawnCoroutine = StartCoroutine(SpawnRoutine());
    }

    public void StopSpawning()
    {
        if (spawnCoroutine == null)
            return;

        StopCoroutine(spawnCoroutine);
        spawnCoroutine = null;
    }

    private IEnumerator SpawnRoutine()
    {
        while (true)
        {
            yield return new WaitForSeconds(CurrentSpawnInterval);

            if (target == null)
                continue;

            SpawnFromPool(poolA);
            SpawnFromPool(poolB);
        }
    }

    private void SpawnFromPool(ObjectPool pool)
    {
        if (pool == null || pool.activeCount >= pool.maxCount)
            return;

        if (pool.prefabs == null || pool.prefabs.Length == 0)
            return;

        GameObject prefab = pool.prefabs[
            Random.Range(0, pool.prefabs.Length)];

        if (prefab == null)
            return;

        if (!prefabPools.TryGetValue(prefab, out Queue<GameObject> queue))
            return;

        GameObject obj;

        if (queue.Count > 0)
        {
            obj = queue.Dequeue();
        }
        else
        {
            obj = Instantiate(prefab, transform);

            instancePools.Add(obj, queue);
            objectPoolLookup.Add(obj, pool);
        }

        obj.transform.position = GetRandomSpawnPosition();
        obj.transform.rotation = Quaternion.identity;

        activeObjects.Add(obj);

        pool.activeCount++;

        obj.SetActive(true);
    }

    private Vector3 GetRandomSpawnPosition()
    {
        float randomDistance = Random.Range(
            Mathf.Min(disA, disB),
            Mathf.Max(disA, disB)
        );

        float direction = Random.value < 0.5f ? -1f : 1f;

        float x = target.position.x + (randomDistance * direction);

        float z = Random.Range(minZ, maxZ);

        return new Vector3(x, spawnY, z);
    }

    public void ReturnToPool(GameObject obj)
    {
        if (obj == null || !activeObjects.Remove(obj))
            return;

        if (objectPoolLookup.TryGetValue(obj, out ObjectPool pool))
        {
            if (pool == poolA)
            {
                Enemy enemy = obj.GetComponent<Enemy>();

                if (enemy != null)
                {
                    enemy.ResetForPool();
                    enemy.ResetForReuse(target);
                }
            }

            else if (pool == poolB)
            {
                Obstacle obstacle = obj.GetComponent<Obstacle>();

                if (obstacle != null)
                    obstacle.ResetObstacle();
            }

            pool.activeCount = Mathf.Max(0, pool.activeCount - 1);
        }

        obj.SetActive(false);

        if (instancePools.TryGetValue(obj, out Queue<GameObject> queue))
        {
            queue.Enqueue(obj);
        }
    }

    public void ResetSpawnRamp()
    {
        elapsedRampTime = 0f;
    }

    private void OnDestroy()
    {
        StopSpawning();
    }
    #endregion

    #region Loading Screen

    private IEnumerator PlayIntroSequence()
    {
        GameManager.Instance.ResetGameData();

        if (loadingCanvas != null)
        {
            loadingCanvas.gameObject.SetActive(true);
            loadingCanvas.alpha = 1f;
            loadingCanvas.interactable = true;
            loadingCanvas.blocksRaycasts = true;
        }

        if (progressBar != null)
            progressBar.value = 0f;

        if (progressText != null)
            progressText.text = "0%";

        yield return StartCoroutine(AnimateLoadingSlider());

        if (loadingCanvas != null)
        {
            yield return loadingCanvas.DOFade(0f, 0.2f)
                .SetEase(Ease.InOutSine)
                .WaitForCompletion();

            loadingCanvas.gameObject.SetActive(false);
            loadingCanvas.alpha = 0f;
            loadingCanvas.interactable = false;
            loadingCanvas.blocksRaycasts = false;
        }

        GameManager.Instance.StartGame();
    }

    private IEnumerator AnimateLoadingSlider()
    {
        if (progressBar == null || progressText == null)
            yield break;

        float displayedProgress = 0f;

        while (displayedProgress < 1f)
        {
            float pauseDuration = Random.Range(0.2f, 0.35f);
            yield return new WaitForSeconds(pauseDuration);

            float segmentDuration = Random.Range(0.1f, 0.3f);
            float segmentStart = displayedProgress;

            float segmentEnd = Mathf.Min(1f, segmentStart + Random.Range(0.12f, 0.28f));

            float elapsed = 0f;

            while (elapsed < segmentDuration)
            {
                elapsed += Time.deltaTime;

                float t = Mathf.Clamp01(elapsed / segmentDuration);

                displayedProgress = Mathf.Lerp(
                    segmentStart,
                    segmentEnd,
                    Mathf.SmoothStep(0f, 1f, t)
                );

                progressBar.value = displayedProgress;

                progressText.text =
                    Mathf.RoundToInt(displayedProgress * 100f) + "%";

                yield return null;
            }

            displayedProgress = segmentEnd;
            progressBar.value = displayedProgress;

            progressText.text =
                Mathf.RoundToInt(displayedProgress * 100f) + "%";
        }

        progressBar.value = 1f;
        progressText.text = "100%";

        yield return new WaitForSeconds(0.4f);
    }

    #endregion
    // Load Equipped Items
    private void LoadEquippedItems()
    {
        int selectedCharacter = PlayerPrefs.GetInt(CHARACTER_KEY, 0);
        int selectedGun = PlayerPrefs.GetInt(GUN_KEY, 0);

        ActivateCharacter(selectedCharacter);
        ActivateGun(selectedGun);
    }

    // Activate Character       
    private void ActivateCharacter(int index)
    {
        if (characters == null || characters.Length == 0)
            return;

        foreach (CharacterEquipment character in characters)
        {
            if (character == null || character.characterObjects == null)
                continue;

            foreach (GameObject obj in character.characterObjects)
            {
                if (obj != null)
                    obj.SetActive(false);
            }
        }

        if (index < 0 || index >= characters.Length)
        {
            Debug.LogWarning(
                "Selected character index is invalid: " + index
            );

            return;
        }

        CharacterEquipment selected = characters[index];

        if (selected == null || selected.characterObjects == null)
            return;

        foreach (GameObject obj in selected.characterObjects)
        {
            if (obj != null)
                obj.SetActive(true);
        }
    }

    // Activate Gun
    private void ActivateGun(int index)
    {
        if (guns == null || guns.Length == 0)
            return;

        foreach (GunEquipment gun in guns)
        {
            if (gun == null || gun.gunObjects == null)
                continue;

            foreach (GameObject obj in gun.gunObjects)
            {
                if (obj != null)
                    obj.SetActive(false);
            }
        }

        if (index < 0 || index >= guns.Length)
        {
            Debug.LogWarning(
                "Selected gun index is invalid: " + index
            );

            return;
        }

        GunEquipment selected = guns[index];

        if (selected == null || selected.gunObjects == null)
            return;

        foreach (GameObject obj in selected.gunObjects)
        {
            if (obj != null)
                obj.SetActive(true);
        }
    }

    private void Update()
    {
        if (!GameManager.Instance.IsGameRunning)
        {
            return;
        }

        elapsedGameTime += Time.deltaTime;
        elapsedRampTime += Time.deltaTime;
        UpdateTimerUI();
    }

    private void UpdateTimerUI()
    {
        if (timerText != null && GameManager.Instance != null)
        {
            timerText.text = GameManager.Instance.FormatTime(
                GameManager.Instance.elapsedTime
            );
        }
    }

    // UPDATE ITEM HUD
    public void UpdateItemHUD()
    {
        if (StoreManager.Instance == null)
            return;

        if (healthQuantityText != null)
        {
            healthQuantityText.text =
                StoreManager.Instance.GetItemCount(StoreItemType.Health).ToString();
        }

        if (ammoQuantityText != null)
        {
            ammoQuantityText.text =
                StoreManager.Instance.GetItemCount(StoreItemType.Ammo).ToString();
        }

        if (extraLifeQuantityText != null)
        {
            extraLifeQuantityText.text =
                StoreManager.Instance.GetItemCount(StoreItemType.ExtraLife).ToString();
        }

        if (teleportQuantityText != null)
        {
            teleportQuantityText.text =
                StoreManager.Instance.GetItemCount(StoreItemType.Teleport).ToString();
        }
    }

}