package com.zelyvaro.zelynk.ui

import android.Manifest
import android.content.pm.PackageManager
import android.util.Size
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.camera.core.CameraSelector
import androidx.camera.core.ImageAnalysis
import androidx.camera.core.Preview
import androidx.camera.lifecycle.ProcessCameraProvider
import androidx.camera.view.PreviewView
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.ime
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.BasicTextField
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.outlined.ArrowBack
import androidx.compose.material.icons.outlined.CheckCircle
import androidx.compose.material.icons.outlined.Computer
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.focus.FocusRequester
import androidx.compose.ui.focus.focusRequester
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.platform.LocalSoftwareKeyboardController
import androidx.lifecycle.compose.LocalLifecycleOwner
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.viewinterop.AndroidView
import androidx.core.content.ContextCompat
import androidx.core.net.toUri
import com.google.zxing.BarcodeFormat
import com.google.zxing.BinaryBitmap
import com.google.zxing.DecodeHintType
import com.google.zxing.MultiFormatReader
import com.google.zxing.PlanarYUVLuminanceSource
import com.google.zxing.common.HybridBinarizer
import com.zelyvaro.zelynk.Nav
import com.zelyvaro.zelynk.R
import com.zelyvaro.zelynk.Screen
import com.zelyvaro.zelynk.ZeLynkApp
import com.zelyvaro.zelynk.net.Phase
import com.zelyvaro.zelynk.net.Target
import com.zelyvaro.zelynk.parsePairUri
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import java.util.concurrent.Executors

@Composable
fun TopBar(title: String, onBack: () -> Unit = { Nav.back() }, actions: @Composable () -> Unit = {}) =
    Row(Modifier.fillMaxWidth().padding(top = 8.dp, bottom = 4.dp), verticalAlignment = Alignment.CenterVertically) {
        IconButton(onBack) { Icon(Icons.AutoMirrored.Outlined.ArrowBack, stringResource(R.string.back), tint = Z.text) }
        Text(title, color = Z.text, fontSize = 19.sp, fontWeight = FontWeight.SemiBold, modifier = Modifier.weight(1f))
        actions()
    }

@Composable
fun PairScreen(target: Target) {
    val app = ZeLynkApp.I
    val session = app.session
    val scope = rememberCoroutineScope()
    var pin by remember { mutableStateOf(target.pin ?: "") }
    var busy by remember { mutableStateOf(false) }
    var done by remember { mutableStateOf(false) }
    val ctx = LocalContext.current
    val res = androidx.compose.ui.platform.LocalResources.current

    fun start() {
        if (busy || pin.length != 6) return
        busy = true
        scope.launch {
            val r = session.connect(target.copy(pin = pin))
            busy = false
            if (r.isSuccess) {
                done = true
                delay(1100)
                Nav.reset(Screen.Home, Screen.Host)
            }
        }
    }
    // QR code : le code est déjà connu, on lance directement.
    LaunchedEffect(Unit) { if (target.pin != null) start() }

    val keyboardOpen = WindowInsets.ime.getBottom(LocalDensity.current) > 0
    Column(Modifier.fillMaxSize().safeDrawingPadding().padding(horizontal = 20.dp)) {
        TopBar(stringResource(R.string.pair_title), onBack = { if (busy) session.disconnect() ; Nav.back() })
        Column(Modifier.fillMaxWidth().weight(1f).verticalScroll(rememberScrollState()).padding(top = if (keyboardOpen) 8.dp else 24.dp),
            horizontalAlignment = Alignment.CenterHorizontally) {
            // Clavier ouvert (surtout en paysage) : on ne garde que l'essentiel pour que les cases restent visibles.
            if (!keyboardOpen) {
                IconTile(Icons.Outlined.Computer, size = 64)
                Gap(14)
                Text(target.name.ifEmpty { target.endpoints.firstOrNull() ?: "" }, color = Z.text, fontSize = 20.sp, fontWeight = FontWeight.SemiBold)
                if (target.name.isNotEmpty()) Dim(target.endpoints.firstOrNull() ?: "", size = 13)
                Gap(30)
            }
            when {
                done -> {
                    Icon(Icons.Outlined.CheckCircle, null, Modifier.size(56.dp), tint = Z.ok)
                    Gap(10)
                    Text(stringResource(R.string.paired_ok), color = Z.text, fontSize = 17.sp)
                }
                busy -> {
                    val code = session.verificationCode
                    if (code != null) {
                        Dim(stringResource(R.string.verify_code).uppercase(), size = 12)
                        Gap(6)
                        Text(code, color = Z.text, fontSize = 40.sp, fontWeight = FontWeight.Bold, letterSpacing = 2.sp)
                        Gap(14)
                        Dim(stringResource(if (session.phase == Phase.AwaitingApproval) R.string.approve_on_pc else R.string.connecting), size = 14)
                    } else Dim(stringResource(R.string.connecting), size = 14)
                    Gap(18)
                    CircularProgressIndicator(color = Z.accent2)
                }
                else -> {
                    Dim(stringResource(R.string.enter_pin), size = 14)
                    Gap(14)
                    // Pas de validation automatique : on attend le bouton ou la touche OK du clavier.
                    PinBoxes(pin, onChange = { pin = it; session.lastError = null }, onDone = { start() })
                    session.lastError?.let { Gap(16); Text(errorText(res, it.code), color = Z.err, fontSize = 14.sp) }
                    Gap(24)
                    Primary(stringResource(R.string.pair_action), { start() }, Modifier.fillMaxWidth(), enabled = pin.length == 6)
                    Gap(16)
                }
            }
        }
    }
}

@Composable
private fun PinBoxes(value: String, onChange: (String) -> Unit, onDone: () -> Unit) {
    val focus = remember { FocusRequester() }
    val keyboard = LocalSoftwareKeyboardController.current
    LaunchedEffect(Unit) { focus.requestFocus(); keyboard?.show() }
    // Clavier numérique ordinaire (pas « mot de passe ») : certains téléphones ouvrent sinon un clavier sécurisé à part.
    BasicTextField(value, { onChange(it.filter(Char::isDigit).take(6)) },
        Modifier.focusRequester(focus).clickable(remember { MutableInteractionSource() }, null) { focus.requestFocus(); keyboard?.show() },
        singleLine = true,
        keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Number, imeAction = ImeAction.Done, autoCorrectEnabled = false),
        keyboardActions = KeyboardActions(onDone = { if (value.length == 6) onDone() }),
        decorationBox = {
            Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                for (i in 0 until 6) {
                    val c = value.getOrNull(i)
                    val active = i == value.length
                    val border = when { active -> Z.accent2; c != null -> Z.dim; else -> Z.faint }
                    Box(Modifier.size(46.dp, 58.dp).clip(RoundedCornerShape(12.dp)).background(Z.surface2)
                        .border(if (active) 2.dp else 1.5.dp, border, RoundedCornerShape(12.dp)),
                        contentAlignment = Alignment.Center) {
                        if (c != null) Text(c.toString(), color = Z.text, fontSize = 26.sp, fontWeight = FontWeight.SemiBold)
                        else if (active) Box(Modifier.size(2.dp, 26.dp).background(Z.accent2))
                    }
                    if (i == 2) Spacer(Modifier.width(6.dp))
                }
            }
        })
}

@Composable
fun ScanScreen() {
    val ctx = LocalContext.current
    val res = androidx.compose.ui.platform.LocalResources.current
    val owner = LocalLifecycleOwner.current
    var granted by remember { mutableStateOf(ContextCompat.checkSelfPermission(ctx, Manifest.permission.CAMERA) == PackageManager.PERMISSION_GRANTED) }
    var invalid by remember { mutableStateOf(false) }
    val ask = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) { granted = it }
    LaunchedEffect(Unit) { if (!granted) ask.launch(Manifest.permission.CAMERA) }

    Box(Modifier.fillMaxSize().background(Color.Black)) {
        if (granted) {
            val executor = remember { Executors.newSingleThreadExecutor() }
            DisposableEffect(Unit) { onDispose { executor.shutdown() } }
            AndroidView({ c ->
                val view = PreviewView(c)
                val providerF = ProcessCameraProvider.getInstance(c)
                providerF.addListener({
                    val provider = providerF.get()
                    val preview = Preview.Builder().build().also { it.surfaceProvider = view.surfaceProvider }
                    val reader = MultiFormatReader().apply { setHints(mapOf(DecodeHintType.POSSIBLE_FORMATS to listOf(BarcodeFormat.QR_CODE))) }
                    var handled = false
                    val analysis = ImageAnalysis.Builder()
                        .setResolutionSelector(androidx.camera.core.resolutionselector.ResolutionSelector.Builder()
                            .setResolutionStrategy(androidx.camera.core.resolutionselector.ResolutionStrategy(Size(1280, 720),
                                androidx.camera.core.resolutionselector.ResolutionStrategy.FALLBACK_RULE_CLOSEST_HIGHER_THEN_LOWER)).build())
                        .setBackpressureStrategy(ImageAnalysis.STRATEGY_KEEP_ONLY_LATEST).build()
                    analysis.setAnalyzer(executor) { img ->
                        try {
                            if (handled) return@setAnalyzer
                            val plane = img.planes[0]
                            val buf = plane.buffer
                            val data = ByteArray(buf.remaining()).also { buf.get(it) }
                            val src = PlanarYUVLuminanceSource(data, plane.rowStride, img.height, 0, 0, img.width, img.height, false)
                            val text = try { reader.decodeWithState(BinaryBitmap(HybridBinarizer(src))).text } catch (e: Exception) { null } finally { reader.reset() }
                            if (text != null) {
                                val t = parsePairUri(text.toUri())
                                if (t != null) {
                                    handled = true
                                    view.post { Nav.replace(Screen.Pair(t)) }
                                } else invalid = true
                            }
                        } finally { img.close() }
                    }
                    provider.unbindAll()
                    provider.bindToLifecycle(owner, CameraSelector.DEFAULT_BACK_CAMERA, preview, analysis)
                }, ContextCompat.getMainExecutor(c))
                view
            }, Modifier.fillMaxSize())
            Box(Modifier.fillMaxSize(), contentAlignment = Alignment.Center) {
                Box(Modifier.size(250.dp).border(3.dp, Z.accent2, RoundedCornerShape(24.dp)))
            }
        }
        Column(Modifier.fillMaxSize().safeDrawingPadding().padding(horizontal = 12.dp)) {
            TopBar(stringResource(R.string.scan_qr))
            Spacer(Modifier.weight(1f))
            Text(stringResource(if (invalid) R.string.qr_invalid else if (granted) R.string.scan_hint else R.string.camera_denied),
                color = if (invalid) Z.warn else Color.White, fontSize = 15.sp,
                modifier = Modifier.align(Alignment.CenterHorizontally).clip(RoundedCornerShape(12.dp)).background(Color(0xAA000000)).padding(14.dp))
            Spacer(Modifier.height(40.dp))
        }
    }
}
