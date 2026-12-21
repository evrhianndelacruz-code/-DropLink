package local.droplink;
import java.util.*;
public class DiscoveryTest {
    public static void main(String[] args){
        String alias="10.0.2.2", lan="192.168.1.10";
        for(boolean oldFirst:new boolean[]{true,false}){
            Discovery d=new Discovery();
            if(oldFirst)d.add(alias,Discovery.V1);
            d.add(alias,args[0]);
            d.add(alias,Discovery.V1);
            d.add(alias,Discovery.V2+" 192.168.1.999");
            d.add(alias,Discovery.V2+" 8.8.8.8");
            if(!d.hosts().equals(Collections.singleton(lan)))throw new AssertionError(d.hosts());
            d.add("192.168.1.55",Discovery.V1);
            if(d.hosts().size()!=2)throw new AssertionError();
        }
        Discovery d=new Discovery();
        d.add(alias,Discovery.V1);
        if(!d.hosts().isEmpty()||!d.legacyAlias())throw new AssertionError();
        d.add(alias,Discovery.V2+" "+alias);
        if(!d.hosts().contains(alias))throw new AssertionError();
        System.out.println("Discovery PASS");
    }
}
