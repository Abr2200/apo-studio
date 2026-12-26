package apostudio.remote;

import java.io.ByteArrayOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.net.HttpURLConnection;
import java.net.Inet4Address;
import java.net.InetAddress;
import java.net.NetworkInterface;
import java.net.URL;
import java.util.ArrayList;
import java.util.Collections;
import java.util.List;
import java.util.concurrent.Callable;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import java.util.concurrent.Future;

/** Talks to the phone remote in APO Studio on the PC. No Android classes here, so it can be tested on a PC. */
final class Api {
    static final int PORT = 8377;
    static final class Reply { final int code; final String text; Reply(int code, String text) { this.code = code; this.text = text; } }
    private Api() { }

    /** "192.168.1.5" or "http://192.168.1.5:8377/" becomes "192.168.1.5:8377"; null when it is not a home address. The PIN never leaves the home network. */
    static String home(String typed) {
        String s = typed == null ? "" : typed.trim().replaceFirst("(?i)^http://", "").replaceFirst("/.*$", ""); String[] hp = s.split(":", -1); if (hp.length > 2) return null; int port = PORT;
        try {
            if (hp.length == 2) port = Integer.parseInt(hp[1]); if (port < 1 || port > 65535) return null; String[] p = hp[0].split("\\.", -1); if (p.length != 4) return null; int[] b = new int[4];
            for (int i = 0; i < 4; i++) { if (!p[i].matches("[0-9]{1,3}")) return null; b[i] = Integer.parseInt(p[i]); if (b[i] > 255) return null; }
            boolean ok = b[0] == 10 || b[0] == 127 || (b[0] == 172 && b[1] >= 16 && b[1] < 32) || (b[0] == 192 && b[1] == 168) || (b[0] == 169 && b[1] == 254); return ok ? b[0] + "." + b[1] + "." + b[2] + "." + b[3] + ":" + port : null;
        } catch (NumberFormatException e) { return null; }
    }

    static Reply call(String host, String method, String path, String token, String body, int wait) throws IOException { int[] code = new int[1]; byte[] b = bytes(host, method, path, token, body, wait, code); return new Reply(code[0], new String(b, "UTF-8")); }
    /** The picture of a sound, or null. */
    static byte[] picture(String host, String token, String id) throws IOException { if (!id.matches("[A-Za-z0-9_-]{1,64}")) return null; int[] code = new int[1]; byte[] b = bytes(host, "GET", "/pic/" + id, token, null, 3000, code); return code[0] == 200 && b.length > 0 ? b : null; }
    private static byte[] bytes(String host, String method, String path, String token, String body, int wait, int[] got) throws IOException {
        HttpURLConnection c = (HttpURLConnection) new URL("http://" + host + path).openConnection();
        try {
            c.setConnectTimeout(wait); c.setReadTimeout(Math.max(wait, 1000) * 2); c.setInstanceFollowRedirects(false); c.setUseCaches(false); c.setRequestMethod(method); if (token != null && !token.isEmpty()) c.setRequestProperty("X-Token", token);
            if (body != null) { byte[] b = body.getBytes("UTF-8"); c.setDoOutput(true); c.setFixedLengthStreamingMode(b.length); c.getOutputStream().write(b); }
            int code = c.getResponseCode(); InputStream in = code < 400 ? c.getInputStream() : c.getErrorStream(); ByteArrayOutputStream o = new ByteArrayOutputStream(); byte[] b = new byte[8192]; int n; if (in != null) while ((n = in.read(b)) > 0) { o.write(b, 0, n); if (o.size() > 5000000) throw new IOException("too long"); } got[0] = code; return o.toByteArray();
        } finally { c.disconnect(); }
    }

    /** This phone's own addresses in home networks. */
    static List<String> mine() {
        List<String> r = new ArrayList<>(); try { for (NetworkInterface n : Collections.list(NetworkInterface.getNetworkInterfaces())) if (n.isUp() && !n.isLoopback()) for (InetAddress a : Collections.list(n.getInetAddresses())) if (a instanceof Inet4Address && home(a.getHostAddress()) != null) r.add(a.getHostAddress()); } catch (IOException e) { /* no network */ } return r;
    }
    /** Asks every address next to this phone whether APO Studio runs there. Takes a few seconds. */
    static String find(List<String> from) {
        ExecutorService pool = Executors.newFixedThreadPool(48); List<Future<String>> all = new ArrayList<>();
        try {
            for (String me : from) { String net = me.substring(0, me.lastIndexOf('.') + 1); for (int i = 1; i < 255; i++) { final String host = net + i + ":" + PORT; if (from.size() > 0 && host.equals(me + ":" + PORT)) continue; all.add(pool.submit(new Callable<String>() { public String call() { try { Reply r = Api.call(host, "GET", "/", null, null, 700); return r.code == 200 && r.text.contains("APO Studio remote") ? host : null; } catch (IOException e) { return null; } } })); } }
            for (Future<String> f : all) try { String h = f.get(); if (h != null) return h; } catch (java.util.concurrent.ExecutionException e) { /* that address did not answer */ } return null;
        } catch (InterruptedException e) { Thread.currentThread().interrupt(); return null; } finally { pool.shutdownNow(); }
    }
}
