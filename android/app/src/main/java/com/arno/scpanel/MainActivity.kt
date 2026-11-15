package com.arno.scpanel

import android.app.Activity
import android.app.AlertDialog
import android.content.Context
import android.content.pm.ActivityInfo
import android.graphics.Color
import android.graphics.Typeface
import android.graphics.drawable.GradientDrawable
import android.os.Build
import android.os.Bundle
import android.os.Handler
import android.os.Looper
import android.provider.Settings
import android.text.InputType
import android.view.Gravity
import android.view.View
import android.view.ViewGroup
import android.view.WindowInsets
import android.view.WindowInsetsController
import android.view.WindowManager
import android.webkit.JavascriptInterface
import android.webkit.WebResourceError
import android.webkit.WebResourceRequest
import android.webkit.WebView
import android.webkit.WebViewClient
import android.widget.Button
import android.widget.EditText
import android.widget.FrameLayout
import android.widget.ImageView
import android.widget.LinearLayout
import android.widget.ScrollView
import android.widget.TextView
import android.window.OnBackInvokedDispatcher
import com.google.mlkit.vision.barcode.common.Barcode
import com.google.mlkit.vision.codescanner.GmsBarcodeScannerOptions
import com.google.mlkit.vision.codescanner.GmsBarcodeScanning
import org.json.JSONObject
import java.util.concurrent.Executors

/**
 * Opens SC Panel's phone page full screen, kept on and without the system bars, as a control
 * panel beside the keyboard. The first time, the PC asks for Allow (or the QR code on its Phone
 * card gives the address and key); after that the app finds the PC on the home network by itself.
 */
class MainActivity : Activity() {
    private val main = Handler(Looper.getMainLooper())
    private val worker = Executors.newSingleThreadExecutor()
    private lateinit var web: WebView
    private lateinit var home: ScrollView
    private lateinit var status: TextView
    private var searching = false

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        window.decorView.setBackgroundColor(NAVY)
        requestedOrientation = ROTATIONS.getValue(savedRotation())
        // Draw into the camera cutout too, rather than leave a black strip over the page.
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) {
            window.setDecorFitsSystemWindows(false)
            window.attributes = window.attributes.apply { layoutInDisplayCutoutMode = WindowManager.LayoutParams.LAYOUT_IN_DISPLAY_CUTOUT_MODE_ALWAYS }
        } else if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.P)
            window.attributes = window.attributes.apply { layoutInDisplayCutoutMode = WindowManager.LayoutParams.LAYOUT_IN_DISPLAY_CUTOUT_MODE_SHORT_EDGES }

        web = WebView(this).apply {
            setBackgroundColor(NAVY)
            settings.javaScriptEnabled = true
            settings.domStorageEnabled = true
            settings.mediaPlaybackRequiresUserGesture = false
            visibility = View.GONE
            // Holding a key on the panel must not open the text-selection menu.
            setOnLongClickListener { true }
            isLongClickable = false
            addJavascriptInterface(Rotator(), "ScPanelApp")
            webViewClient = object : WebViewClient() {
                override fun onReceivedError(view: WebView, request: WebResourceRequest, error: WebResourceError) {
                    if (!request.isForMainFrame) return
                    showHome()
                    status.text = "Lost SC Panel. Looking for it again…"
                    connect()
                }
            }
        }
        home = ScrollView(this).apply { addView(homeScreen()) }
        val root = FrameLayout(this).apply {
            addView(home, ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT)
            addView(web, ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT)
        }
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R)
            root.setOnApplyWindowInsetsListener { _, insets ->
                val bars = insets.getInsets(WindowInsets.Type.systemBars() or WindowInsets.Type.displayCutout())
                home.setPadding(bars.left, bars.top, bars.right, bars.bottom)
                insets
            }
        setContentView(root)

        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
            onBackInvokedDispatcher.registerOnBackInvokedCallback(OnBackInvokedDispatcher.PRIORITY_DEFAULT) { back() }
        }
    }

    /** Turns the page by hand, for when the phone's rotation is locked: auto follows the phone and its
     *  lock; landscape and portrait follow the sensor between their two ways up, lock or not. */
    private inner class Rotator {
        @JavascriptInterface
        fun rotation(): String = savedRotation()

        /** The next way round, saved for next time; returns its name. */
        @JavascriptInterface
        fun rotate(): String {
            val next = ROTATIONS.keys.toList().let { it[(it.indexOf(savedRotation()) + 1) % it.size] }
            getSharedPreferences(ROTATION_PREFS, Context.MODE_PRIVATE).edit().putString("rotation", next).apply()
            main.post { requestedOrientation = ROTATIONS.getValue(next) }
            return next
        }
    }

    private fun savedRotation() = getSharedPreferences(ROTATION_PREFS, Context.MODE_PRIVATE).getString("rotation", null)?.takeIf { it in ROTATIONS } ?: "auto"

    @Deprecated("Android 13 and later use the back callback")
    override fun onBackPressed() = back()

    /** Back from the page goes to the app's home screen; back from there closes the app. */
    private fun back() {
        if (web.visibility == View.VISIBLE) showHome() else finish()
    }

    override fun onResume() {
        super.onResume()
        web.onResume()
        if (web.visibility != View.VISIBLE) connect()
    }

    override fun onPause() {
        super.onPause()
        web.onPause()
    }

    /** Opens the page with the saved key; without one, or when the PC has a new one, finds the PC
     *  on the network and asks it for the key, which takes a click on Allow there. */
    private fun connect() {
        if (searching) return
        searching = true
        status.text = "Looking for SC Panel…"
        val link = Panel.saved(this)
        worker.execute {
            val opened = link?.let { Panel.find(this, it) }
            if (opened != null) {
                main.post { done(); open(opened.first, opened.second) }
                return@execute
            }
            val found = Panel.search(this, link?.host, link?.port ?: 8767)
            if (found == null) {
                main.post { done("Couldn't find SC Panel on this network. Check it's running with the phone panel on, and that this phone is on the same Wi-Fi as the PC.") }
                return@execute
            }
            main.post { status.text = "Found ${found.computer}. Click Allow on the PC to connect this phone." }
            when (val answer = Panel.pair(this, found, deviceName())) {
                is Pairing.Allowed -> {
                    val state = Panel.state(answer.link)
                    main.post {
                        Panel.save(this, answer.link)
                        if (state == null) done("Allowed, but SC Panel stopped answering. Try again.") else { done(); open(answer.link, state) }
                    }
                }
                Pairing.Denied -> main.post { done("Not allowed on the PC.") }
                Pairing.Busy -> main.post { done("Another phone is waiting for an answer on the PC. Try again in a minute.") }
                Pairing.NoAnswer -> main.post { done("No answer from the PC. Try again, and click Allow when it asks.") }
            }
        }
    }

    private fun done(message: String? = null) {
        searching = false
        message?.let { status.text = it }
    }

    @Suppress("UNUSED_PARAMETER")
    private fun open(link: Link, state: JSONObject) {
        Panel.save(this, link)
        showPage(link)
    }

    /** The name the phone goes by in its settings, else its model. */
    private fun deviceName() =
        Settings.Global.getString(contentResolver, Settings.Global.DEVICE_NAME)?.takeIf { it.isNotBlank() } ?: Build.MODEL

    private fun showPage(link: Link) {
        status.text = "Connected to ${link.host}."
        if (web.url != link.page) web.loadUrl(link.page)
        web.visibility = View.VISIBLE
        home.visibility = View.GONE
        window.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) window.insetsController?.let {
            it.hide(WindowInsets.Type.systemBars())
            it.systemBarsBehavior = WindowInsetsController.BEHAVIOR_SHOW_TRANSIENT_BARS_BY_SWIPE
        }
    }

    private fun showHome() {
        web.visibility = View.GONE
        home.visibility = View.VISIBLE
        window.clearFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) window.insetsController?.show(WindowInsets.Type.systemBars())
    }

    private fun use(text: String?) {
        val link = text?.let { Link.parse(it) }
        if (link == null) {
            status.text = "That isn't SC Panel's phone link. It starts with http:// and ends with ?k= and a key."
            return
        }
        Panel.save(this, link)
        connect()
    }

    private fun scan() {
        val options = GmsBarcodeScannerOptions.Builder().setBarcodeFormats(Barcode.FORMAT_QR_CODE).build()
        GmsBarcodeScanning.getClient(this, options).startScan()
            .addOnSuccessListener { use(it.rawValue) }
            .addOnFailureListener { status.text = "The scanner didn't start (${it.message}). You can type the link instead." }
    }

    private fun typeLink() {
        val field = EditText(this).apply {
            hint = "http://192.168.1.10:8767/?k=…"
            inputType = InputType.TYPE_TEXT_VARIATION_URI
            setText(Panel.saved(this@MainActivity)?.page ?: "")
        }
        AlertDialog.Builder(this)
            .setTitle("SC Panel's phone link")
            .setMessage("It's under the QR code in SC Panel on the PC.")
            .setView(field)
            .setPositiveButton("Connect") { _, _ -> use(field.text.toString()) }
            .setNegativeButton("Cancel", null)
            .show()
    }

    private fun homeScreen(): View {
        val column = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(dp(20), dp(24), dp(20), dp(24))
        }
        column.addView(ImageView(this).apply { setImageResource(R.drawable.logo) }, LinearLayout.LayoutParams(dp(120), dp(120)).apply { gravity = Gravity.CENTER_HORIZONTAL })
        column.addView(text("SC Panel", 22f, TEXT, bold = true).apply { gravity = Gravity.CENTER })
        column.addView(text("Your Star Citizen keybinds as a touch panel.", 14f, MUTED).apply { gravity = Gravity.CENTER; setPadding(0, dp(2), 0, dp(16)) })

        val connection = card(column, "Connection")
        status = text("", 14f, TEXT2)
        connection.addView(status)
        connection.addView(button("Find SC Panel", primary = true) { connect() })
        connection.addView(text("Searches your Wi-Fi for the PC. The first time, click Allow on the PC.", 12.5f, MUTED).apply { setPadding(0, dp(8), 0, 0) })
        connection.addView(button("Scan QR code instead") { scan() })
        connection.addView(button("Type the link") { typeLink() })

        column.addView(text("Presses keys on your PC, as if typed there. Use it on your home Wi-Fi.", 12f, MUTED).apply { gravity = Gravity.CENTER; setPadding(0, dp(12), 0, 0) })
        return column
    }

    private fun card(parent: LinearLayout, title: String): LinearLayout {
        val card = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(dp(16), dp(14), dp(16), dp(16))
            background = rounded(SURFACE, LINE, 12)
        }
        card.addView(text(title.uppercase(), 11.5f, MUTED, bold = true).apply { letterSpacing = 0.1f; setPadding(0, 0, 0, dp(10)) })
        parent.addView(card, LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT).apply { bottomMargin = dp(12) })
        return card
    }

    private fun button(label: String, primary: Boolean = false, act: () -> Unit) = Button(this).apply {
        text = label
        isAllCaps = false
        textSize = 15f
        setTextColor(if (primary) NAVY else TEXT)
        typeface = Typeface.DEFAULT_BOLD
        background = if (primary) rounded(ACCENT, ACCENT, 10) else rounded(SURFACE2, LINE2, 10)
        stateListAnimator = null
        setOnClickListener { act() }
        layoutParams = LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, dp(48)).apply { topMargin = dp(10) }
    }

    private fun text(value: String, size: Float, color: Int, bold: Boolean = false) = TextView(this).apply {
        text = value
        textSize = size
        setTextColor(color)
        if (bold) typeface = Typeface.DEFAULT_BOLD
    }

    private fun rounded(fill: Int, stroke: Int, radius: Int) = GradientDrawable().apply {
        setColor(fill)
        setStroke(dp(1), stroke)
        cornerRadius = dp(radius).toFloat()
    }

    private fun dp(value: Int) = (value * resources.displayMetrics.density).toInt()

    private companion object {
        const val ROTATION_PREFS = "rotation"
        val ROTATIONS = linkedMapOf(
            "auto" to ActivityInfo.SCREEN_ORIENTATION_FULL_USER,
            "landscape" to ActivityInfo.SCREEN_ORIENTATION_SENSOR_LANDSCAPE,
            "portrait" to ActivityInfo.SCREEN_ORIENTATION_SENSOR_PORTRAIT
        )
        val NAVY = Color.parseColor("#080D16")
        val SURFACE = Color.parseColor("#101A29")
        val SURFACE2 = Color.parseColor("#152236")
        val LINE = Color.parseColor("#26364C")
        val LINE2 = Color.parseColor("#3A5270")
        val TEXT = Color.parseColor("#E8EEF7")
        val TEXT2 = Color.parseColor("#A8B7CA")
        val MUTED = Color.parseColor("#71839A")
        val ACCENT = Color.parseColor("#35E3F0")
    }
}
