package local.droplink;
import java.util.*;
final class Discovery {
    static final String V1="DropLink-Native-1",V2="DropLink-Native-2";
    private final Set<String> legacy=new LinkedHashSet<>(),advertised=new LinkedHashSet<>(),answered=new HashSet<>();
    private static boolean privateIp(String value){
        if(!value.matches("[0-9]{1,3}(\\.[0-9]{1,3}){3}"))return false;
        String[] parts=value.split("\\.");
        for(String p:parts)if(Integer.parseInt(p)>255||p.length()>1&&p.startsWith("0"))return false;
        int a=Integer.parseInt(parts[0]),b=Integer.parseInt(parts[1]);
        return a==10||a==192&&b==168||a==172&&b>=16&&b<=31;
    }
    void add(String source,String packet){
        if(!privateIp(source))return;
        if(packet.equals(V1))legacy.add(source);
        if(!packet.startsWith(V2+" "))return;
        String address=packet.substring(V2.length()+1);
        if(!privateIp(address))return;
        answered.add(source);
        advertised.add(address);
    }
    boolean legacyAlias(){return legacy.contains("10.0.2.2")&&!answered.contains("10.0.2.2");}
    Set<String> hosts(){
        Set<String> results=new LinkedHashSet<>(advertised);
        for(String source:legacy)
            if(!answered.contains(source)&&!source.equals("10.0.2.2"))results.add(source);
        return results;
    }
}
