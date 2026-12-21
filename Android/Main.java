package local.droplink;
import android.app.*;
import android.os.*;
import android.content.*;
import android.widget.*;
import android.view.*;
import android.graphics.drawable.GradientDrawable;
import android.provider.*;
import android.net.Uri;
import android.database.Cursor;
import java.io.*;
import java.net.*;
import java.util.*;
import java.util.concurrent.*;

public class Main extends Activity {
    LinearLayout body;
    TextView status,details;
    EditText ip;
    Button find,connect,send,disconnect;
    volatile Peer peer;
    AlertDialog dialog;
    int dp(int n){return (int)(n*getResources().getDisplayMetrics().density);}
    void add(View v){
        LinearLayout.LayoutParams p=new LinearLayout.LayoutParams(-1,-2);
        p.bottomMargin=dp(14);body.addView(v,p);
    }
    TextView label(String t,int size,int color){
        TextView v=new TextView(this);v.setText(t);v.setTextSize(size);v.setTextColor(color);add(v);return v;
    }
    Button button(String t,boolean main,View.OnClickListener click){
        Button b=new Button(this);b.setAllCaps(false);b.setText(t);b.setTextSize(17);
        GradientDrawable bg=new GradientDrawable();bg.setCornerRadius(dp(14));bg.setColor(main?0xff87f1c1:0xff24313b);
        b.setBackground(bg);b.setTextColor(main?0xff10161c:0xffffffff);b.setMinHeight(dp(54));
        b.setOnClickListener(click);add(b);return b;
    }
    public void onCreate(Bundle state){
        super.onCreate(state);
        ScrollView scroll=new ScrollView(this);scroll.setBackgroundColor(0xff10161c);
        body=new LinearLayout(this);body.setOrientation(LinearLayout.VERTICAL);body.setPadding(dp(24),dp(50),dp(24),dp(48));scroll.addView(body);
        setContentView(scroll);
        label("DropLink",36,0xff87f1c1);
        label("File sharing on your local network",17,0xffb8cad6);
        status=label("On your PC, open DropLink and select Host.",20,0xffffffff);
        find=button("Find nearby PCs",false,v->discover());
        ip=new EditText(this);ip.setHint("Host PC address, e.g. 192.168.1.12");ip.setTextSize(16);ip.setSingleLine(true);
        ip.setKeyListener(android.text.method.DigitsKeyListener.getInstance("0123456789."));add(ip);
        connect=button("Connect to PC",true,v->join());
        send=button("Choose files to send",true,v->{
            Intent pick=new Intent(Intent.ACTION_OPEN_DOCUMENT).setType("*/*").addCategory(Intent.CATEGORY_OPENABLE).putExtra(Intent.EXTRA_ALLOW_MULTIPLE,true);
            startActivityForResult(pick,1);
        });
        disconnect=button("Disconnect",false,v->{if(peer!=null)peer.close();});
        details=label("Received files go to Downloads/DropLink.",16,0xffb8cad6);mode(false,false);
    }
    void mode(boolean active,boolean paired){
        for(View v:new View[]{find,ip,connect})v.setVisibility(active?View.GONE:View.VISIBLE);
        disconnect.setVisibility(active?View.VISIBLE:View.GONE);send.setVisibility(paired?View.VISIBLE:View.GONE);
        send.setEnabled(paired);body.setKeepScreenOn(active);
    }
    void discover(){
        String original=ip.getText().toString();
        find.setEnabled(false);details.setText("Looking for a host...");
        new Thread(()->{
            Discovery results=new Discovery();
            try(DatagramSocket udp=new DatagramSocket()){
                udp.setBroadcast(true);
                for(String version:new String[]{Discovery.V2,Discovery.V1}){
                    byte[] msg=version.getBytes("US-ASCII");
                    udp.send(new DatagramPacket(msg,msg.length,InetAddress.getByName("255.255.255.255"),48772));
                }
                long until=SystemClock.elapsedRealtime()+1900;
                while(SystemClock.elapsedRealtime()<until){
                    udp.setSoTimeout((int)Math.max(1,until-SystemClock.elapsedRealtime()));
                    DatagramPacket r=new DatagramPacket(new byte[80],80);udp.receive(r);
                    if(r.getPort()==48772)results.add(r.getAddress().getHostAddress(),new String(r.getData(),0,r.getLength(),"US-ASCII"));
                }
            }catch(IOException ignored){}
            Set<String> hosts=results.hosts();
            runOnUiThread(()->{
                find.setEnabled(true);if(peer!=null||isFinishing()||isDestroyed())return;
                if(!original.equals(ip.getText().toString())){details.setText("Manual address kept.");return;}
                if(hosts.isEmpty()&&results.legacyAlias()){
                    details.setText("The emulator returned 10.0.2.2. Enter the Wi-Fi address shown on the PC or update DropLink on Windows.");return;
                }
                if(!original.isEmpty()&&!original.equals("10.0.2.2")&&!hosts.isEmpty()&&!hosts.contains(original))hosts.add(original);
                details.setText(hosts.isEmpty()?"No host found. Enter the PC address manually.":hosts.size()==1?"PC found. Tap Connect to PC.":"Choose a PC and tap Connect.");
                if(hosts.size()==1)ip.setText(hosts.iterator().next());
                if(hosts.size()>1){String[] a=hosts.toArray(new String[0]);new AlertDialog.Builder(this).setItems(a,(d,i)->ip.setText(a[i])).show();}
            });
        }).start();
    }
    void join(){
        String address=ip.getText().toString();
        try{
            if(!address.matches("[0-9]{1,3}(\\.[0-9]{1,3}){3}"))throw new IOException();
            for(String s:address.split("\\."))if(Integer.parseInt(s)>255)throw new IOException();
            if(!InetAddress.getByName(address).isSiteLocalAddress())throw new IOException();
        }catch(Exception e){details.setText("Enter the private IPv4 address shown on your PC.");return;}
        mode(true,false);status.setText("Connecting to "+address);details.setText("");
        Peer p=new Peer(){
            Uri pending;
            boolean ask(String text)throws Exception{
                CompletableFuture<Boolean> response=new CompletableFuture<>();
                runOnUiThread(()->{
                    if(stopped||peer!=this||isDestroyed()){response.complete(false);return;}
                    dialog=new AlertDialog.Builder(Main.this).setTitle("DropLink").setMessage(text)
                       .setPositiveButton("Allow",(d,i)->response.complete(true))
                       .setNegativeButton("Decline",(d,i)->response.complete(false))
                       .setOnDismissListener(d->response.complete(false)).show();
                });
                return response.get();
            }
            void ready(){runOnUiThread(()->{mode(true,true);status.setText("Connected to "+address);details.setText("Keep DropLink open during transfers.");});}
            void progress(String text){runOnUiThread(()->{if(peer==this)details.setText(text);});}
            OutputStream open(String name)throws Exception{
                ContentValues values=new ContentValues();
                values.put(MediaStore.Downloads.DISPLAY_NAME,name);
                values.put(MediaStore.Downloads.RELATIVE_PATH,Environment.DIRECTORY_DOWNLOADS+"/DropLink");
                values.put(MediaStore.Downloads.IS_PENDING,1);
                pending=getContentResolver().insert(MediaStore.Downloads.EXTERNAL_CONTENT_URI,values);
                if(pending==null)throw new IOException("Cannot create file");
                try{return new BufferedOutputStream(Objects.requireNonNull(getContentResolver().openOutputStream(pending)));}
                catch(Exception e){finishFile(false);throw e;}
            }
            void finishFile(boolean ok)throws Exception{
                if(ok){
                    ContentValues values=new ContentValues();values.put(MediaStore.Downloads.IS_PENDING,0);
                    if(getContentResolver().update(pending,values,null,null)!=1)throw new IOException("Could not save file");
                }else getContentResolver().delete(pending,null,null);
                pending=null;
            }
        };
        peer=p;
        new Thread(()->{
            try{p.connect(address);}catch(EOFException end){p.progress("The PC disconnected.");}catch(Exception e){if(!p.stopped)p.progress("Connection ended. "+e.getMessage());}
            finally{p.close();runOnUiThread(()->{if(dialog!=null)dialog.dismiss();peer=null;mode(false,false);status.setText("Disconnected");});}
        }).start();
    }
    protected void onActivityResult(int request,int result,Intent intent){
        super.onActivityResult(request,result,intent);
        Peer p=peer;if(p==null||request!=1||result!=RESULT_OK||intent==null)return;
        ArrayList<Uri> files=new ArrayList<>();
        ClipData clips=intent.getClipData();
        if(clips!=null){for(int i=0;i<clips.getItemCount();i++)files.add(clips.getItemAt(i).getUri());}
        else if(intent.getData()!=null)files.add(intent.getData());
        send.setEnabled(false);
        new Thread(()->{
            try{
                for(Uri uri:files){
                    String name;long size;
                    try(Cursor c=getContentResolver().query(uri,new String[]{OpenableColumns.DISPLAY_NAME,OpenableColumns.SIZE},null,null,null)){
                        if(c==null||!c.moveToFirst()||c.isNull(1)||c.getLong(1)<0){p.progress("Choose a local file with a known size.");continue;}
                        name=c.getString(0);size=c.getLong(1);
                    }
                    try(InputStream source=getContentResolver().openInputStream(uri)){
                        if(source==null)throw new IOException("Cannot open file");
                        p.progress("Waiting for PC approval - "+name);
                        p.progress((p.send(name,size,source)?"Delivered - ":"Declined - ")+name);
                    }
                }
            }catch(Exception e){p.progress("Transfer stopped. "+e.getMessage());p.close();}
            finally{runOnUiThread(()->{if(peer==p)send.setEnabled(true);});}
        }).start();
    }
    protected void onDestroy(){if(dialog!=null)dialog.dismiss();if(peer!=null)peer.close();super.onDestroy();}
}


