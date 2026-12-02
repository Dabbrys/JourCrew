namespace YayinSansuru.Core;

/// <summary>Yayın Görüntüsü penceresini görünür masaüstünün dışına taşımak için konum.</summary>
public static class WindowPlacement
{
    /// <summary>
    /// Bütün monitörleri kapsayan sanal ekranın sağına, 200 px boşlukla. Pencere açık kalır
    /// (küçültülmez) ki Live Studio yakalamaya devam edebilsin; ama hiçbir monitörde görünmez.
    /// </summary>
    public static (int X, int Y) OffScreen(int vsLeft, int vsTop, int vsRight, int vsBottom, int width, int height) =>
        (vsRight + 200, vsTop);
}
