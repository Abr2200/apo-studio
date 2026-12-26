package apostudio.remote;

import android.app.Activity;
import android.content.SharedPreferences;
import android.content.res.ColorStateList;
import android.graphics.Color;
import android.graphics.Typeface;
import android.graphics.drawable.GradientDrawable;
import android.graphics.drawable.RippleDrawable;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.os.SystemClock;
import android.text.InputType;
import android.view.Gravity;
import android.view.HapticFeedbackConstants;
import android.view.View;
import android.view.ViewGroup;
import android.view.inputmethod.EditorInfo;
import android.view.inputmethod.InputMethodManager;
import android.widget.Button;
import android.widget.EditText;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.SeekBar;
import android.widget.TextView;
import java.io.IOException;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import org.json.JSONArray;
import org.json.JSONException;
import org.json.JSONObject;

/** One screen: connect to the PC, then the soundboard and the volume sliders. */
public final class Main extends Activity {
    private static final int BG = 0xFF202020, PANEL = 0xFF2A2A2A, TEXT = 0xFFF2F2F2, MUTED = 0xFFA0A0A0, ACCENT = 0xFF4CC2FF, BTN = 0xFF484848, LINE = 0xFF5A5A5A;
    private final Handler ui = new Handler(Looper.getMainLooper());
    private final ExecutorService net = Executors.newSingleThreadExecutor(), seek = Executors.newSingleThreadExecutor(); // presses never wait for a search
    private SharedPreferences keep; private String host = "", token = "", last = ""; private boolean shown, asking, volumes; private long touched;
    private LinearLayout root, body; private TextView say; private ScrollView scroll;

    private interface Done { void go(Api.Reply r); }

    @Override protected void onCreate(Bundle b) {
        super.onCreate(b); getWindow().setStatusBarColor(BG); getWindow().setNavigationBarColor(PANEL); keep = getSharedPreferences("remote", MODE_PRIVATE); host = keep.getString("host", ""); token = keep.getString("token", ""); volumes = keep.getBoolean("volumes", false);
        root = col(); root.setBackgroundColor(BG); setContentView(root); if (token.isEmpty()) connect(""); else { frame(); tell("Connecting to your PC…"); }
    }
    @Override protected void onResume() { super.onResume(); shown = true; ui.removeCallbacks(tick); ui.post(tick); }
    @Override protected void onPause() { shown = false; ui.removeCallbacks(tick); super.onPause(); }
    @Override protected void onDestroy() { net.shutdown(); seek.shutdownNow(); super.onDestroy(); }
    private final Runnable tick = new Runnable() { public void run() { if (!shown) return; load(); ui.postDelayed(this, 2000); } };

    // ---------- talking to the PC ----------
    private void send(final String method, final String path, final String text, final Done done) {
        final String h = host, t = token; if (net.isShutdown()) return; net.execute(new Runnable() { public void run() { Api.Reply r = null; try { r = Api.call(h, method, path, t, text, 3000); } catch (IOException e) { /* shown below */ } final Api.Reply x = r; ui.post(new Runnable() { public void run() { if (!isDestroyed() && h.equals(host)) done.go(x); } }); } });
    }
    private void load() {
        if (token.isEmpty() || asking || SystemClock.uptimeMillis() - touched < 1500) return; asking = true;
        send("GET", "/list", null, new Done() { public void go(Api.Reply r) {
            asking = false; if (token.isEmpty()) return; if (r == null) { tell("Your PC does not answer. Is APO Studio open with the phone remote on, and is this phone on the same Wi-Fi?"); return; } if (r.code == 401) { out("Type the new PIN shown on your PC."); return; }
            tell(""); if (r.code != 200 || r.text.equals(last) || SystemClock.uptimeMillis() - touched < 1500) return; last = r.text; draw();
        } });
    }
    private void press(String id) { send("POST", "/do", id, new Done() { public void go(Api.Reply r) { if (r == null) tell("Your PC does not answer."); else if (r.code == 401) out("Type the new PIN shown on your PC."); else if (r.code == 404) tell("That is no longer there."); ui.postDelayed(new Runnable() { public void run() { load(); } }, 250); } }); }
    private void out(String why) { token = ""; last = ""; keep.edit().remove("token").apply(); connect(why); }

    // ---------- connect ----------
    private void connect(String why) {
        asking = false;
        root.removeAllViews(); body = null; final LinearLayout p = col(); p.setPadding(dp(20), dp(28), dp(20), dp(20)); ScrollView s = new ScrollView(this); s.setFillViewport(true); s.addView(p); root.addView(s, new LinearLayout.LayoutParams(-1, -1));
        p.addView(text("APO Studio", 24, TEXT, true)); p.addView(gap(text("On your PC, open APO Studio, then Settings, Extras, and turn on the phone remote. Both must be on the same Wi-Fi.", 15, MUTED, false), 8));
        final EditText at = box("Address, like 192.168.1.5", InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_VARIATION_URI), pin = box("PIN", InputType.TYPE_CLASS_NUMBER); at.setText(host); say = text(why, 15, ACCENT, false); say.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
        final Button find = button("Find my PC", false), go = button("Connect", true); p.addView(gap(find, 22)); p.addView(gap(at, 12)); p.addView(gap(pin, 12)); p.addView(gap(go, 12)); p.addView(gap(say, 14));
        find.setOnClickListener(new View.OnClickListener() { public void onClick(View v) {
            find.setEnabled(false); find.setText("Searching…"); tell(""); seek.execute(new Runnable() { public void run() { final String h = Api.find(Api.mine()); ui.post(new Runnable() { public void run() { if (isDestroyed()) return; find.setEnabled(true); find.setText("Find my PC"); if (h == null) tell("No PC found. Check that the phone remote is on, or type the address shown on your PC."); else { at.setText(h); tell("Found your PC. Now type the PIN it shows."); pin.requestFocus(); } } }); } });
        } });
        go.setOnClickListener(new View.OnClickListener() { public void onClick(View v) {
            final String h = Api.home(at.getText().toString()); final String code = pin.getText().toString().trim(); if (h == null) { tell("That is not a home network address. Type it exactly as your PC shows it."); return; } if (code.length() != 6) { tell("The PIN has 6 digits."); return; }
            host = h; go.setEnabled(false); tell("Connecting…"); send("POST", "/pin", code, new Done() { public void go(Api.Reply r) {
                go.setEnabled(true); if (r == null) tell("Your PC does not answer. Check the address and the Wi-Fi."); else if (r.code == 423) tell("Too many wrong tries. Turn the phone remote off and on again on your PC."); else if (r.code != 200 || r.text.length() != 48) tell("That PIN is not right.");
                else { token = r.text; last = ""; keep.edit().putString("host", host).putString("token", token).apply(); ((InputMethodManager) getSystemService(INPUT_METHOD_SERVICE)).hideSoftInputFromWindow(pin.getWindowToken(), 0); frame(); load(); }
            } });
        } });
        pin.setImeOptions(EditorInfo.IME_ACTION_GO); pin.setOnEditorActionListener(new TextView.OnEditorActionListener() { public boolean onEditorAction(TextView v, int a, android.view.KeyEvent e) { if (a != EditorInfo.IME_ACTION_GO) return false; go.performClick(); return true; } });
    }

    // ---------- the remote ----------
    private Button tabSounds, tabVolume; private LinearLayout bar;
    private void frame() {
        root.removeAllViews(); LinearLayout top = row(); top.setPadding(dp(12), dp(12), dp(12), dp(4)); tabSounds = button("Sounds", false); tabVolume = button("Volume", false); top.addView(tabSounds, even(0)); top.addView(tabVolume, even(8)); root.addView(top);
        say = text("", 14, ACCENT, false); say.setPadding(dp(14), dp(4), dp(14), dp(4)); say.setVisibility(View.GONE); say.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE); root.addView(say);
        body = col(); body.setPadding(dp(12), 0, dp(12), dp(16)); scroll = new ScrollView(this); scroll.addView(body); root.addView(scroll, new LinearLayout.LayoutParams(-1, 0, 1)); bar = row(); bar.setPadding(dp(12), dp(8), dp(12), dp(8)); bar.setBackgroundColor(PANEL); root.addView(bar);
        View.OnClickListener c = new View.OnClickListener() { public void onClick(View v) { volumes = v == tabVolume; keep.edit().putBoolean("volumes", volumes).apply(); scroll.scrollTo(0, 0); draw(); } }; tabSounds.setOnClickListener(c); tabVolume.setOnClickListener(c); draw();
    }
    private void draw() {
        if (body == null) return; paint(tabSounds, !volumes); paint(tabVolume, volumes); tabSounds.setSelected(!volumes); tabVolume.setSelected(volumes); if (last.isEmpty()) return; int y = scroll.getScrollY(); body.removeAllViews(); bar.removeAllViews();
        try {
            JSONObject d = new JSONObject(last); JSONArray g = d.getJSONArray("groups"); int sounds = 0; for (int i = 0; i < g.length(); i++) { JSONObject x = g.getJSONObject(i); JSONArray b = x.getJSONArray("b"); if (b.length() == 0) continue; boolean clips = b.getJSONObject(0).getString("i").startsWith("clip:"); if (clips) sounds++; if (clips != volumes) grid(x.getString("n"), b); }
            if (!volumes && sounds == 0) body.addView(gap(text("No sounds yet. Add some on the Soundboard page in APO Studio.", 15, MUTED, false), 16));
            if (volumes) { JSONArray v = d.optJSONArray("vol"); if (v == null) body.addView(gap(text("Update APO Studio on your PC to get volume sliders.", 15, MUTED, false), 16)); else { head("Volume"); for (int i = 0; i < v.length(); i++) slider(v.getJSONObject(i)); } }
            JSONArray b = d.getJSONArray("bar"); for (int i = 0; i < b.length(); i++) bar.addView(key(b.getJSONObject(i), 52), even(i == 0 ? 0 : 8));
        } catch (JSONException e) { tell("Your PC sent something this app does not know. Update both."); }
        final int back = y; scroll.post(new Runnable() { public void run() { scroll.scrollTo(0, back); } });
    }
    private void head(String s) { TextView t = text(s, 14, MUTED, true); if (android.os.Build.VERSION.SDK_INT >= 28) t.setAccessibilityHeading(true); body.addView(gap(t, 16)); }
    private void grid(String name, JSONArray b) throws JSONException {
        head(name); int across = Math.max(2, getResources().getConfiguration().screenWidthDp / 170); for (int i = 0; i < b.length(); i += across) { LinearLayout r = row(); for (int k = 0; k < across; k++) r.addView(i + k < b.length() ? key(b.getJSONObject(i + k), 62) : new View(this), even(k == 0 ? 0 : 8)); body.addView(gap(r, 8)); }
    }
    private Button key(JSONObject q, int high) throws JSONException {
        final String id = q.getString("i"); final Button b = button(q.getString("n"), q.optBoolean("on")); b.setSelected(q.optBoolean("on")); b.setMinHeight(dp(high)); b.setMaxLines(3); b.setEllipsize(android.text.TextUtils.TruncateAt.END); b.setOnClickListener(new View.OnClickListener() { public void onClick(View v) { v.performHapticFeedback(HapticFeedbackConstants.VIRTUAL_KEY); press(id); } }); return b;
    }
    private void slider(JSONObject q) throws JSONException {
        final String id = q.getString("i"), name = q.getString("n"); LinearLayout h = row(); TextView n = text(name, 15, TEXT, false); final TextView v = text(q.getInt("v") + "%", 15, MUTED, false); h.addView(n, new LinearLayout.LayoutParams(0, -2, 1)); h.addView(v); body.addView(gap(h, 12));
        SeekBar s = new SeekBar(this); s.setMax(100); s.setProgress(q.getInt("v")); s.setContentDescription(name); s.setMinimumHeight(dp(48)); s.setPadding(dp(14), dp(12), dp(14), dp(12)); s.setProgressTintList(ColorStateList.valueOf(ACCENT)); s.setThumbTintList(ColorStateList.valueOf(ACCENT)); body.addView(s, new LinearLayout.LayoutParams(-1, dp(48)));
        s.setOnSeekBarChangeListener(new SeekBar.OnSeekBarChangeListener() {
            int now; boolean waiting; final Runnable go = new Runnable() { public void run() { waiting = false; send("POST", "/do", id + "=" + now, new Done() { public void go(Api.Reply r) { if (r == null) tell("Your PC does not answer."); } }); } };
            public void onProgressChanged(SeekBar b, int p, boolean user) { v.setText(p + "%"); if (!user) return; touched = SystemClock.uptimeMillis(); now = p; if (!waiting) { waiting = true; ui.postDelayed(go, 90); } } // the last position is always sent
            public void onStartTrackingTouch(SeekBar b) { touched = SystemClock.uptimeMillis() + 60000; } public void onStopTrackingTouch(SeekBar b) { touched = SystemClock.uptimeMillis(); }
        });
    }

    // ---------- looks ----------
    private void tell(String s) { if (say == null) return; say.setText(s); say.setVisibility(s.isEmpty() ? View.GONE : View.VISIBLE); }
    private int dp(float v) { return Math.round(v * getResources().getDisplayMetrics().density); }
    private LinearLayout col() { LinearLayout l = new LinearLayout(this); l.setOrientation(LinearLayout.VERTICAL); return l; }
    private LinearLayout row() { return new LinearLayout(this); }
    private LinearLayout.LayoutParams even(int left) { LinearLayout.LayoutParams p = new LinearLayout.LayoutParams(0, -1, 1); p.leftMargin = dp(left); return p; }
    private View gap(View v, int top) { LinearLayout.LayoutParams p = new LinearLayout.LayoutParams(-1, -2); p.topMargin = dp(top); v.setLayoutParams(p); return v; }
    private TextView text(String s, int size, int color, boolean bold) { TextView t = new TextView(this); t.setText(s); t.setTextSize(size); t.setTextColor(color); if (bold) t.setTypeface(Typeface.DEFAULT, Typeface.BOLD); return t; }
    private GradientDrawable shape(int fill, int edge) { GradientDrawable d = new GradientDrawable(); d.setColor(fill); d.setCornerRadius(dp(7)); d.setStroke(dp(1), edge); return d; }
    private void paint(Button b, boolean on) { b.setTextColor(on ? Color.BLACK : TEXT); b.setBackground(new RippleDrawable(ColorStateList.valueOf(0x55FFFFFF), shape(on ? ACCENT : BTN, on ? ACCENT : LINE), null)); }
    private Button button(String s, boolean on) { Button b = new Button(this); b.setText(s); b.setAllCaps(false); b.setTextSize(15); b.setMinHeight(dp(50)); b.setMinimumWidth(0); b.setMinWidth(0); b.setPadding(dp(8), dp(6), dp(8), dp(6)); b.setGravity(Gravity.CENTER); b.setStateListAnimator(null); paint(b, on); return b; }
    private EditText box(String hint, int type) { EditText e = new EditText(this); e.setHint(hint); e.setHintTextColor(MUTED); e.setTextColor(TEXT); e.setTextSize(18); e.setSingleLine(); e.setInputType(type); e.setPadding(dp(12), dp(12), dp(12), dp(12)); e.setBackground(shape(PANEL, LINE)); return e; }
}
